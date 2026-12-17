using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Text.Json;

namespace MeteorFlash.OfflineHost;

/// <summary>
/// OPUS-MT（MarianMT）ONNX 引擎。
/// 优先加载带 KV cache 的 merged decoder：每步只输入新 token，复杂度 O(n) 并支持 beam search；
/// 旧模型目录只有非缓存 decoder 时自动回退到逐 token 全量重算的贪心解码。
/// </summary>
public sealed class OpusMtEngine : IDisposable
{
    private readonly InferenceSession _encoder;
    private readonly InferenceSession? _legacyDecoder;
    private readonly InferenceSession? _mergedDecoder;
    private readonly UnigramTokenizer _tokenizer;
    private readonly string _dirName;
    private readonly int _decoderStartId;
    private readonly int _eosId;
    private readonly int _maxPositions;
    private readonly List<int>? _prefixIds;
    private readonly List<(string Input, string Output)> _cachePairs = new();
    private readonly int _heads;
    private readonly int _headDim;
    private readonly bool _mergedInputIds = true;
    private readonly bool _mergedEncoderHidden = true;
    private readonly bool _mergedEncoderMask = true;

    public OpusMtEngine(string modelDir)
    {
        _dirName = Path.GetFileName(modelDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).ToLowerInvariant();

        var encPath = FirstExisting(modelDir, "encoder_model_quantized.onnx", "encoder_model_int8.onnx", "encoder_model.onnx");
        var mergedPath = FirstExisting(modelDir,
            "decoder_model_merged_quantized.onnx", "decoder_model_merged_int8.onnx",
            "decoder_model_merged_uint8.onnx", "decoder_model_merged.onnx");
        var decPath = FirstExisting(modelDir, "decoder_model_quantized.onnx", "decoder_model_int8.onnx", "decoder_model.onnx");
        var tokPath = Path.Combine(modelDir, "tokenizer.json");
        var configPath = Path.Combine(modelDir, "config.json");
        if (encPath == null || (mergedPath == null && decPath == null) || !File.Exists(tokPath))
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

        InferenceSession? merged = null;
        InferenceSession? legacy = null;
        var cachePairs = new List<(string Input, string Output)>();
        int heads = 8, headDim = 64;
        bool mergedInputIds = false, mergedEncoderHidden = false, mergedEncoderMask = false;
        if (mergedPath != null)
        {
            try
            {
                var candidate = new InferenceSession(mergedPath, opts);
                foreach (var kv in candidate.InputMetadata)
                {
                    if (!kv.Key.StartsWith("past_key_values.", StringComparison.Ordinal)) continue;
                    var present = "present." + kv.Key["past_key_values.".Length..];
                    if (!candidate.OutputMetadata.ContainsKey(present)) continue;
                    cachePairs.Add((kv.Key, present));
                    if (kv.Value.Dimensions.Length >= 4)
                    {
                        if (kv.Value.Dimensions[1] > 0) heads = kv.Value.Dimensions[1];
                        if (kv.Value.Dimensions[3] > 0) headDim = kv.Value.Dimensions[3];
                    }
                }
                mergedInputIds = candidate.InputMetadata.ContainsKey("input_ids");
                mergedEncoderHidden = candidate.InputMetadata.ContainsKey("encoder_hidden_states");
                mergedEncoderMask = candidate.InputMetadata.ContainsKey("encoder_attention_mask");
                if (cachePairs.Count > 0 && mergedInputIds && mergedEncoderHidden && candidate.OutputMetadata.ContainsKey("logits"))
                {
                    merged = candidate;
                }
                else
                {
                    candidate.Dispose();
                }
            }
            catch (Exception ex)
            {
                Log($"merged decoder unavailable, falling back: {ex.Message}");
            }
        }

        if (merged != null)
        {
            _mergedDecoder = merged;
            _cachePairs.AddRange(cachePairs);
            _heads = heads;
            _headDim = headDim;
            _mergedInputIds = mergedInputIds;
            _mergedEncoderHidden = mergedEncoderHidden;
            _mergedEncoderMask = mergedEncoderMask;
        }
        else
        {
            if (decPath == null)
                throw new FileNotFoundException("离线模型缺少 decoder: " + modelDir);
            legacy = new InferenceSession(decPath, opts);
            _legacyDecoder = legacy;
        }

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

        Log($"engine loaded: {_dirName} enc={Path.GetFileName(encPath)} dec=" +
            (_mergedDecoder != null ? Path.GetFileName(mergedPath) + " (merged KV-cache)" : Path.GetFileName(decPath) + " (legacy)"));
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

    /// <summary>翻译一段文本。<paramref name="beamSize"/> = 1 为贪心，2 / 4 为 beam search（需要 merged decoder）。</summary>
    public string Translate(string text, string from, string to, CancellationToken ct, int beamSize = 1)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var ids = _tokenizer.Encode(text, _prefixIds);
        if (ids.Count > _maxPositions - 8)
            ids = ids.Take(_maxPositions - 8).ToList();
        // 截断后保证末尾有 EOS
        if (ids.Count == 0 || ids[^1] != _eosId) ids.Add(_eosId);

        int srcLen = ids.Count;
        var srcTensor = new DenseTensor<long>(ids.ToArray(), new[] { 1, srcLen });
        var maskData = Enumerable.Repeat(1L, srcLen).ToArray();
        var maskTensor = new DenseTensor<long>(maskData, new[] { 1, srcLen });

        using var encOut = _encoder.Run(new[]
        {
            NamedOnnxValue.CreateFromTensor("input_ids", srcTensor),
            NamedOnnxValue.CreateFromTensor("attention_mask", maskTensor),
        });
        var hidden = encOut.First().AsTensor<float>();
        var hiddenDim = hidden.Dimensions[2];
        var hiddenArr = hidden.ToArray(); // 拷贝以便重复喂给 decoder

        int maxNew = Math.Min(Math.Min(220, (int)(srcLen * 2.2) + 16), _maxPositions - 1);
        maxNew = Math.Max(1, maxNew);
        int beam = Math.Clamp(beamSize, 1, 4);
        List<int> generated;
        if (_mergedDecoder != null)
        {
            generated = beam > 1
                ? DecodeMergedBeam(hiddenArr, srcLen, hiddenDim, maskData, maxNew, beam, ct)
                : DecodeMergedGreedy(hiddenArr, srcLen, hiddenDim, maskData, maxNew, ct);
        }
        else
        {
            generated = DecodeLegacy(hiddenArr, srcLen, hiddenDim, maskTensor, maxNew, ct);
        }

        return _tokenizer.Decode(generated);
    }

    // ---------------- merged decoder（KV cache） ----------------

    private List<int> DecodeMergedGreedy(float[] hiddenArr, int srcLen, int hiddenDim, long[] maskData, int maxNew, CancellationToken ct)
    {
        var generated = new List<int>();
        Dictionary<string, DenseTensor<float>>? cache = null;
        long lastToken = _decoderStartId;
        for (int step = 0; step < maxNew; step++)
        {
            ct.ThrowIfCancellationRequested();
            var inputs = BuildMergedInputs(new[] { lastToken }, hiddenArr, srcLen, hiddenDim, maskData, cache, useCache: step > 0);
            using var decOut = _mergedDecoder!.Run(inputs);
            var logits = FindOutput(decOut, "logits").AsTensor<float>();
            int next = ArgMaxLast(logits, 1);
            cache = SnapshotCache(decOut, cache);
            if (next == _eosId) break;
            generated.Add(next);
            lastToken = next;
        }
        return generated;
    }

    private sealed class Beam
    {
        public List<int> Tokens = new();
        public double Score;
    }

    private sealed class Candidate
    {
        public int Parent;
        public int Token;
        public double Score;
        public bool Eos;
    }

    private List<int> DecodeMergedBeam(float[] hiddenArr, int srcLen, int hiddenDim, long[] maskData,
        int maxNew, int beams, CancellationToken ct)
    {
        var active = new List<Beam> { new() };
        var finished = new List<Beam>();
        Dictionary<string, DenseTensor<float>>? cache = null;

        for (int step = 0; step < maxNew && active.Count > 0; step++)
        {
            ct.ThrowIfCancellationRequested();
            var inputIds = new long[active.Count];
            for (int i = 0; i < active.Count; i++)
                inputIds[i] = step == 0 ? _decoderStartId : active[i].Tokens[^1];

            var inputs = BuildMergedInputs(inputIds, hiddenArr, srcLen, hiddenDim, maskData, cache, useCache: step > 0);
            using var decOut = _mergedDecoder!.Run(inputs);
            var logitsTensor = FindOutput(decOut, "logits").AsTensor<float>();
            var cacheNow = SnapshotCache(decOut, cache);
            var logits = logitsTensor.ToArray();
            int vocab = logitsTensor.Dimensions[2];
            int seq = logitsTensor.Dimensions[1];
            int rowSize = seq * vocab;

            var candidates = new List<Candidate>(active.Count * beams * 2);
            int k = Math.Min(vocab, Math.Max(beams * 2, beams + 1));
            for (int i = 0; i < active.Count; i++)
            {
                var top = TopKLogProbs(logits, i * rowSize + (seq - 1) * vocab, vocab, k);
                foreach (var (token, logProb) in top)
                {
                    var score = active[i].Score + logProb;
                    if (token == _eosId)
                    {
                        if (active[i].Tokens.Count > 0)
                            candidates.Add(new Candidate { Parent = i, Token = token, Score = score, Eos = true });
                    }
                    else
                    {
                        candidates.Add(new Candidate { Parent = i, Token = token, Score = score });
                    }
                }
            }
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

            var nextActive = new List<Beam>();
            var nextParents = new List<int>();
            foreach (var cand in candidates)
            {
                if (cand.Eos)
                {
                    finished.Add(new Beam
                    {
                        Tokens = new List<int>(active[cand.Parent].Tokens),
                        Score = cand.Score,
                    });
                    continue;
                }
                if (nextActive.Count >= beams) continue;
                var seqTokens = new List<int>(active[cand.Parent].Tokens) { cand.Token };
                nextActive.Add(new Beam { Tokens = seqTokens, Score = cand.Score });
                nextParents.Add(cand.Parent);
            }

            if (nextActive.Count == 0) break;

            // 把上一轮 KV cache 按父 beam 重排 / 复制，得到与新 batch 对齐的缓存
            var parents = nextParents.ToArray();
            cache = new Dictionary<string, DenseTensor<float>>();
            foreach (var (inputName, _) in _cachePairs)
            {
                if (cacheNow.TryGetValue(inputName, out var past))
                    cache[inputName] = GatherBatch(past, parents);
            }
            active = nextActive;
        }

        var finals = new List<Beam>(finished);
        finals.AddRange(active);
        if (finals.Count == 0) return new List<int>();
        Beam best = finals[0];
        double bestNorm = NormalizedScore(best);
        for (int i = 1; i < finals.Count; i++)
        {
            var norm = NormalizedScore(finals[i]);
            if (norm > bestNorm)
            {
                best = finals[i];
                bestNorm = norm;
            }
        }
        return best.Tokens;
    }

    private static double NormalizedScore(Beam b) =>
        b.Score / Math.Pow(Math.Max(1, b.Tokens.Count), 0.6);

    /// <summary>返回指定行 logits 的 log-softmax 后 top-k（token, logprob），按分值从高到低。</summary>
    private static List<(int Token, double LogProb)> TopKLogProbs(float[] logits, int offset, int vocab, int k)
    {
        double max = double.NegativeInfinity;
        for (int v = 0; v < vocab; v++)
        {
            var val = logits[offset + v];
            if (val > max) max = val;
        }
        double sum = 0;
        for (int v = 0; v < vocab; v++)
            sum += Math.Exp(logits[offset + v] - max);
        double logSum = Math.Log(Math.Max(sum, 1e-30));

        var topTokens = new int[k];
        var topVals = new double[k];
        for (int i = 0; i < k; i++) { topTokens[i] = -1; topVals[i] = double.NegativeInfinity; }
        for (int v = 0; v < vocab; v++)
        {
            double lp = logits[offset + v] - max - logSum;
            if (lp <= topVals[k - 1]) continue;
            int pos = k - 1;
            while (pos > 0 && lp > topVals[pos - 1])
            {
                topVals[pos] = topVals[pos - 1];
                topTokens[pos] = topTokens[pos - 1];
                pos--;
            }
            topVals[pos] = lp;
            topTokens[pos] = v;
        }
        var result = new List<(int, double)>(k);
        for (int i = 0; i < k; i++)
            if (topTokens[i] >= 0) result.Add((topTokens[i], topVals[i]));
        return result;
    }

    private List<NamedOnnxValue> BuildMergedInputs(long[] inputIds, float[] hiddenArr, int srcLen, int hiddenDim,
        long[] maskData, Dictionary<string, DenseTensor<float>>? cache, bool useCache)
    {
        int batch = inputIds.Length;
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(inputIds, new[] { batch, 1 })),
        };

        var hiddenData = new float[batch * srcLen * hiddenDim];
        for (int b = 0; b < batch; b++)
            Array.Copy(hiddenArr, 0, hiddenData, b * srcLen * hiddenDim, srcLen * hiddenDim);
        if (_mergedEncoderHidden)
            inputs.Add(NamedOnnxValue.CreateFromTensor("encoder_hidden_states",
                new DenseTensor<float>(hiddenData, new[] { batch, srcLen, hiddenDim })));

        if (_mergedEncoderMask)
        {
            var mask = new long[batch * srcLen];
            for (int b = 0; b < batch; b++)
                Array.Copy(maskData, 0, mask, b * srcLen, srcLen);
            inputs.Add(NamedOnnxValue.CreateFromTensor("encoder_attention_mask",
                new DenseTensor<long>(mask, new[] { batch, srcLen })));
        }

        foreach (var (inputName, _) in _cachePairs)
        {
            if (cache != null && cache.TryGetValue(inputName, out var past))
            {
                inputs.Add(NamedOnnxValue.CreateFromTensor(inputName, past));
            }
            else
            {
                // 首步不使用 cache：提供 0 长度的 past 张量；no-cache 分支会忽略其内容
                inputs.Add(NamedOnnxValue.CreateFromTensor(inputName,
                    new DenseTensor<float>(new float[0], new[] { batch, _heads, 0, _headDim })));
            }
        }
        inputs.Add(NamedOnnxValue.CreateFromTensor("use_cache_branch",
            new DenseTensor<bool>(new[] { useCache }, new[] { 1 })));
        return inputs;
    }

    private Dictionary<string, DenseTensor<float>> SnapshotCache(
        IReadOnlyCollection<DisposableNamedOnnxValue> outputs,
        Dictionary<string, DenseTensor<float>>? previous)
    {
        var map = new Dictionary<string, DenseTensor<float>>(StringComparer.Ordinal);
        foreach (var (inputName, outputName) in _cachePairs)
        {
            DisposableNamedOnnxValue? found = null;
            foreach (var o in outputs)
                if (o.Name == outputName) { found = o; break; }
            if (found == null) continue;
            var tensor = found.AsTensor<float>();
            // 缓存分支里 encoder cross-attention 的 present 是 0 长度的占位输出：
            // 编码器 K/V 只在首步计算一次，后续步骤必须继续复用首步结果
            if (inputName.Contains(".encoder.", StringComparison.Ordinal) &&
                previous != null && previous.TryGetValue(inputName, out var prev) &&
                prev.Dimensions.Length >= 3 && prev.Dimensions[2] > 0)
            {
                map[inputName] = prev;
                continue;
            }
            map[inputName] = new DenseTensor<float>(tensor.ToArray(), tensor.Dimensions.ToArray());
        }
        return map;
    }

    private static DenseTensor<float> GatherBatch(DenseTensor<float> tensor, int[] parents)
    {
        var dims = tensor.Dimensions.ToArray();
        int oldBatch = dims[0];
        dims[0] = parents.Length;
        int stride = 1;
        for (int i = 1; i < dims.Length; i++) stride *= dims[i];
        var src = tensor.ToArray();
        var dst = new float[parents.Length * stride];
        for (int b = 0; b < parents.Length; b++)
        {
            int srcRow = parents[b] < oldBatch ? parents[b] : 0;
            Array.Copy(src, srcRow * stride, dst, b * stride, stride);
        }
        return new DenseTensor<float>(dst, dims);
    }

    private static DisposableNamedOnnxValue FindOutput(IReadOnlyCollection<DisposableNamedOnnxValue> outputs, string name)
    {
        foreach (var o in outputs)
            if (o.Name == name) return o;
        throw new InvalidOperationException("模型输出缺少: " + name);
    }

    // ---------------- legacy decoder（无缓存，贪心） ----------------

    private List<int> DecodeLegacy(float[] hiddenArr, int srcLen, int hiddenDim, DenseTensor<long> maskTensor,
        int maxNew, CancellationToken ct)
    {
        var decIds = new List<long> { _decoderStartId };
        var generated = new List<int>();
        var decoder = _legacyDecoder!;
        var decInputName = decoder.InputMetadata.ContainsKey("input_ids") ? "input_ids" : "decoder_input_ids";
        var encHiddenName = decoder.InputMetadata.ContainsKey("encoder_hidden_states") ? "encoder_hidden_states" : "last_hidden_state";
        var encMaskName = decoder.InputMetadata.ContainsKey("encoder_attention_mask") ? "encoder_attention_mask" : null;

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

            using var decOut = decoder.Run(inputs);
            var logits = decOut.First().AsTensor<float>();
            int next = ArgMaxLast(logits, decLen);
            if (next == _eosId) break;
            generated.Add(next);
            decIds.Add(next);
        }
        return generated;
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
        _legacyDecoder?.Dispose();
        _mergedDecoder?.Dispose();
    }
}
