using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Text.Json;

namespace MeteorFlash.OfflineHost;

/// <summary>OPUS-MT（MarianMT）ONNX 引擎：单段文本贪心解码（非缓存 decoder，稳妥优先）。</summary>
public sealed class OpusMtEngine : IDisposable
{
    private readonly InferenceSession _encoder;
    private readonly InferenceSession _decoder;
    private readonly UnigramTokenizer _tokenizer;
    private readonly string _dirName;
    private readonly int _decoderStartId;
    private readonly int _eosId;
    private readonly int _maxPositions;
    private readonly List<int>? _prefixIds;

    public OpusMtEngine(string modelDir)
    {
        _dirName = Path.GetFileName(modelDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).ToLowerInvariant();

        var encPath = FirstExisting(modelDir, "encoder_model_quantized.onnx", "encoder_model_int8.onnx", "encoder_model.onnx");
        var decPath = FirstExisting(modelDir, "decoder_model_quantized.onnx", "decoder_model_int8.onnx", "decoder_model.onnx");
        var tokPath = Path.Combine(modelDir, "tokenizer.json");
        var configPath = Path.Combine(modelDir, "config.json");
        if (encPath == null || decPath == null || !File.Exists(tokPath))
            throw new FileNotFoundException("离线模型文件不完整: " + modelDir);

        _tokenizer = new UnigramTokenizer(tokPath);

        var opts = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
        };
        _encoder = new InferenceSession(encPath, opts);
        _decoder = new InferenceSession(decPath, opts);

        // 优先从模型 config.json 读取；缺失时回退到 MarianMT 的常用值
        _decoderStartId = ReadConfigInt(configPath, "decoder_start_token_id", 65000);
        _eosId = ReadConfigInt(configPath, "eos_token_id", _tokenizer.EosId);
        _maxPositions = Math.Max(64, ReadConfigInt(configPath, "max_position_embeddings", 512));

        // opus-mt-en-zh 是多目标模型，需要把目标语言 token 放在源序列最前面
        if (_dirName == "en-zh")
        {
            var id = _tokenizer.PieceId(">>cmn_Hans<<");
            if (id >= 0) _prefixIds = new List<int> { id };
        }

        Log($"engine loaded: {_dirName} enc={Path.GetFileName(encPath)} dec={Path.GetFileName(decPath)}");
    }

    private static string? FirstExisting(string dir, params string[] names)
    {
        foreach (var n in names)
        {
            var p = Path.Combine(dir, n);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    private static int ReadConfigInt(string configPath, string property, int fallback)
    {
        try
        {
            if (!File.Exists(configPath)) return fallback;
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            if (doc.RootElement.TryGetProperty(property, out var el) &&
                el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v))
                return v;
        }
        catch { }
        return fallback;
    }

    private static void Log(string msg) => Console.Error.WriteLine($"[{DateTime.Now:HH:mm:ss}] {msg}");

    public string Translate(string text, string from, string to, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var ids = _tokenizer.Encode(text, _prefixIds);
        if (ids.Count > _maxPositions - 8)
            ids = ids.Take(_maxPositions - 8).ToList();
        // 截断后保证末尾有 EOS
        if (ids.Count == 0 || ids[^1] != _eosId) ids.Add(_eosId);

        int srcLen = ids.Count;
        var srcTensor = new DenseTensor<long>(ids.ToArray(), new[] { 1, srcLen });
        var maskTensor = new DenseTensor<long>(Enumerable.Repeat(1L, srcLen).ToArray(), new[] { 1, srcLen });

        using var encOut = _encoder.Run(new[]
        {
            NamedOnnxValue.CreateFromTensor("input_ids", srcTensor),
            NamedOnnxValue.CreateFromTensor("attention_mask", maskTensor),
        });
        var hidden = encOut.First().AsTensor<float>();
        var hiddenDim = hidden.Dimensions[2];
        var hiddenArr = hidden.ToArray(); // 拷贝以便重复喂给 decoder

        var decIds = new List<long> { _decoderStartId };
        var generated = new List<int>();
        int maxNew = Math.Min(220, (int)(srcLen * 2.2) + 16);
        var decInputName = _decoder.InputMetadata.ContainsKey("input_ids") ? "input_ids" : "decoder_input_ids";
        var encHiddenName = _decoder.InputMetadata.ContainsKey("encoder_hidden_states") ? "encoder_hidden_states" : "last_hidden_state";
        var encMaskName = _decoder.InputMetadata.ContainsKey("encoder_attention_mask") ? "encoder_attention_mask" : null;

        for (int step = 0; step < maxNew; step++)
        {
            ct.ThrowIfCancellationRequested();
            int decLen = decIds.Count;
            var decTensor = new DenseTensor<long>(decIds.ToArray(), new[] { 1, decLen });
            var hiddenTensor = new DenseTensor<float>(hiddenArr, new[] { 1, srcLen, hiddenDim });
            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor(decInputName, decTensor),
                NamedOnnxValue.CreateFromTensor(encHiddenName, hiddenTensor),
            };
            if (encMaskName != null)
                inputs.Add(NamedOnnxValue.CreateFromTensor(encMaskName, maskTensor));

            using var decOut = _decoder.Run(inputs);
            var logits = decOut.First().AsTensor<float>();
            int next = ArgMaxLast(logits, decLen);
            if (next == _eosId) break;
            generated.Add(next);
            decIds.Add(next);
        }

        return _tokenizer.Decode(generated);
    }

    private static int ArgMaxLast(Tensor<float> logits, int seqLen)
    {
        // logits shape: [1, seqLen, vocab]
        int vocab = logits.Dimensions[2];
        int best = 0;
        float bestVal = float.NegativeInfinity;
        for (int v = 0; v < vocab; v++)
        {
            float val = logits[0, seqLen - 1, v];
            if (val > bestVal)
            {
                bestVal = val;
                best = v;
            }
        }
        return best;
    }

    public void Dispose()
    {
        _encoder.Dispose();
        _decoder.Dispose();
    }
}
