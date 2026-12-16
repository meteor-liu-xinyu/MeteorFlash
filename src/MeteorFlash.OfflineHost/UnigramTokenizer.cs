using System.Text.Json;

namespace MeteorFlash.OfflineHost;

/// <summary>
/// 从 HF tokenizers 的 tokenizer.json 读取 Unigram 词表，实现最小可用的 SentencePiece 编码/解码。
/// 仅覆盖 OPUS-MT（Marian）模型所需：空白切分 + Metaspace(▁) + Viterbi unigram。
/// </summary>
public sealed class UnigramTokenizer
{
    private readonly Dictionary<string, int> _pieceToId = new(StringComparer.Ordinal);
    private readonly float[] _scores;
    private readonly string[] _pieces;
    private readonly int _unkId;
    private readonly int _eosId;
    private readonly int _padId;
    private readonly int _maxPieceLen;
    private readonly float _minScore;

    public int EosId => _eosId;
    public int PadId => _padId;
    public int UnkId => _unkId;

    public UnigramTokenizer(string tokenizerJsonPath)
    {
        using var stream = File.OpenRead(tokenizerJsonPath);
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var model = root.GetProperty("model");
        _unkId = model.TryGetProperty("unk_id", out var u) ? u.GetInt32() : 1;
        // 特殊 token 的最终值优先由 added_tokens 覆盖（见下）
        _eosId = 0;
        _padId = 65000;

        var vocab = model.GetProperty("vocab");
        int count = vocab.GetArrayLength();
        _scores = new float[count];
        _pieces = new string[count];
        int i = 0;
        int maxLen = 1;
        float minScore = float.MaxValue;
        foreach (var item in vocab.EnumerateArray())
        {
            string piece = item[0].GetString() ?? "";
            float score = item[1].GetSingle();
            _pieces[i] = piece;
            _scores[i] = score;
            if (!_pieceToId.ContainsKey(piece)) _pieceToId[piece] = i;
            if (piece.Length > maxLen) maxLen = piece.Length;
            if (score < minScore) minScore = score;
            i++;
        }
        _maxPieceLen = maxLen;
        _minScore = minScore;

        // 特殊 token id：优先从 added_tokens 中取 </s> / <pad> / <unk>
        if (root.TryGetProperty("added_tokens", out var added) && added.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in added.EnumerateArray())
            {
                var content = t.TryGetProperty("content", out var c) ? c.GetString() : null;
                var id = t.TryGetProperty("id", out var idEl) ? idEl.GetInt32() : -1;
                if (id < 0) continue;
                if (content == "</s>") _eosId = id;
                else if (content == "<pad>") _padId = id;
                else if (content == "<unk>") _unkId = id;
            }
        }
    }

    public int PieceId(string piece) => _pieceToId.TryGetValue(piece, out var id) ? id : -1;

    /// <summary>编码为 token id 序列（含末尾 EOS）。prefixIds 会加在最前面（如 >>cmn_Hans<<）。</summary>
    public List<long> Encode(string text, IEnumerable<int>? prefixIds = null)
    {
        text = NormalizeSpaces(text);
        var s = "▁" + text.Replace(' ', '▁');
        int n = s.Length;

        // Viterbi
        var best = new float[n + 1];
        var backPos = new int[n + 1];
        var backId = new int[n + 1];
        Array.Fill(best, float.NegativeInfinity);
        best[0] = 0;
        float unkScore = _minScore - 10f;

        for (int i = 0; i < n; i++)
        {
            if (float.IsNegativeInfinity(best[i])) continue;
            int maxJ = Math.Min(n, i + _maxPieceLen);
            for (int j = i + 1; j <= maxJ; j++)
            {
                if (_pieceToId.TryGetValue(s[i..j], out var pid))
                {
                    float sc = best[i] + _scores[pid];
                    if (sc > best[j])
                    {
                        best[j] = sc;
                        backPos[j] = i;
                        backId[j] = pid;
                    }
                }
            }
            // 未知字符：单字符回退（尽量把连续未知字符合并成一个 <unk> 更常见，这里逐字即可）
            float us = best[i] + unkScore;
            if (us > best[i + 1])
            {
                best[i + 1] = us;
                backPos[i + 1] = i;
                backId[i + 1] = UnknownIdAt(s, i);
            }
        }

        var ids = new List<long>();
        if (prefixIds != null)
            foreach (var p in prefixIds) ids.Add(p);
        int pos = n;
        var rev = new List<int>();
        while (pos > 0)
        {
            rev.Add(backId[pos]);
            pos = backPos[pos];
        }
        rev.Reverse();
        foreach (var id in rev) ids.Add(id);
        ids.Add(_eosId);
        return ids;
    }

    private int UnknownIdAt(string s, int i)
    {
        // 若单字符本身在词表里就用它，否则 unk
        return _pieceToId.TryGetValue(s[i].ToString(), out var id) ? id : _unkId;
    }

    /// <summary>把生成的 token id 还原为文本（Metaspace 解码，去掉特殊 token）。</summary>
    public string Decode(IEnumerable<int> ids)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var id in ids)
        {
            if (id < 0 || id >= _pieces.Length) continue;
            var p = _pieces[id];
            if (p == "</s>" || p == "<pad>" || p == "<unk>") continue;
            if (p.Length >= 4 && p.StartsWith(">>", StringComparison.Ordinal) && p.EndsWith("<<", StringComparison.Ordinal)) continue;
            sb.Append(p);
        }
        return sb.ToString().Replace('▁', ' ').Trim();
    }

    private static string NormalizeSpaces(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        bool lastSpace = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(ch);
                lastSpace = false;
            }
        }
        return sb.ToString().Trim();
    }
}
