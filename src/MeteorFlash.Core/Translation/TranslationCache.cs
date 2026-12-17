using System.Security.Cryptography;
using System.Text;

namespace MeteorFlash.Core.Translation;

/// <summary>
/// 本地内存翻译缓存（LRU + TTL）。只存在于当前进程内存中，退出即清空，不写磁盘、不上传。
/// 缓存键包含服务、语言对、原文与服务配置（BaseUrl / 模型 / 系统提示词），
/// 不含 API Key，避免凭据进入缓存键；修改模型或提示词后不会误用旧译文。
/// </summary>
public sealed class TranslationCache
{
    private sealed class Entry
    {
        public string Key = "";
        public ServiceResult Value = null!;
        public DateTimeOffset CreatedAt;
    }

    private readonly Dictionary<string, LinkedListNode<Entry>> _map = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _lru = new();
    private readonly object _lock = new();
    private readonly Func<DateTimeOffset> _clock;

    public TranslationCache(Func<DateTimeOffset>? clock = null) => _clock = clock ?? (() => DateTimeOffset.Now);

    public int Capacity { get; init; } = 300;
    public TimeSpan Ttl { get; init; } = TimeSpan.FromMinutes(15);
    public int Count { get { lock (_lock) return _map.Count; } }

    public static string BuildKey(string serviceId, string from, string to, ServiceConfig cfg, string text, string? variant = null)
    {
        // 规范化空白，动态翻译时尾随空格 / 换行差异不应造成多余请求
        var normalized = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        var raw = string.Join('\u0001', serviceId.ToLowerInvariant(), from, to, normalized,
            cfg.BaseUrl ?? "", cfg.Model ?? "", cfg.SystemPrompt ?? "", variant ?? "");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    public bool TryGet(string key, out ServiceResult? result)
    {
        lock (_lock)
        {
            if (!_map.TryGetValue(key, out var node))
            {
                result = null;
                return false;
            }
            if (_clock() - node.Value.CreatedAt > Ttl)
            {
                _lru.Remove(node);
                _map.Remove(key);
                result = null;
                return false;
            }
            if (node != _lru.First)
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
            }
            result = CloneCached(node.Value.Value);
            return true;
        }
    }

    public void Set(string key, ServiceResult result)
    {
        if (result.Status != ResultStatus.Success) return;
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var old))
            {
                _lru.Remove(old);
                _map.Remove(key);
            }
            var node = new LinkedListNode<Entry>(new Entry
            {
                Key = key,
                Value = Clone(result),
                CreatedAt = _clock(),
            });
            _lru.AddFirst(node);
            _map[key] = node;
            while (_map.Count > Math.Max(1, Capacity) && _lru.Last != null)
            {
                var last = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(last.Value.Key);
            }
        }
    }

    /// <summary>只移除指定键（手动重试时先清掉这一条，避免重新拿到旧译文）。</summary>
    public void Remove(string key)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _map.Remove(key);
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    private static ServiceResult Clone(ServiceResult r) => new()
    {
        ServiceId = r.ServiceId,
        ServiceName = r.ServiceName,
        Status = r.Status,
        Kind = r.Kind,
        Text = r.Text,
        Error = r.Error,
        ElapsedMs = r.ElapsedMs,
        Dictionary = r.Dictionary,
    };

    private static ServiceResult CloneCached(ServiceResult r)
    {
        var c = Clone(r);
        c.FromCache = true;
        c.ElapsedMs = 0;
        return c;
    }
}
