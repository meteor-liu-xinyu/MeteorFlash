namespace MeteorFlash.Core.Translation;

public enum ServiceHealthState
{
    Closed,
    Open,
    HalfOpen,
}

/// <summary>
/// 在线服务熔断器：连续失败达到阈值后短暂暂停该服务，冷却结束后放行探测请求；
/// 探测成功恢复正常，失败则延长冷却（指数退避，封顶 <see cref="MaxCooldown"/>）。
/// 本地服务、联网状态检测和业务性拒绝（额度不足）不走这里。
/// </summary>
public sealed class ServiceHealthMonitor
{
    private sealed class State
    {
        public ServiceHealthState Health = ServiceHealthState.Closed;
        public int Failures;
        public int ConsecutiveOpens;
        public DateTimeOffset OpenUntil;
        public DateTimeOffset LastFailureAt;
        public string LastError = "";
    }

    private readonly Dictionary<string, State> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private readonly Func<DateTimeOffset> _clock;

    public ServiceHealthMonitor(Func<DateTimeOffset>? clock = null) => _clock = clock ?? (() => DateTimeOffset.Now);

    /// <summary>连续失败多少次后开启熔断，默认 3。</summary>
    public int FailureThreshold { get; init; } = 3;

    /// <summary>首次熔断冷却时间，默认 60 秒。</summary>
    public TimeSpan BaseCooldown { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>退避后的最大冷却时间，默认 5 分钟。</summary>
    public TimeSpan MaxCooldown { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>尝试调用服务；返回 false 时 <paramref name="retryAfter"/> 为剩余冷却时间。</summary>
    public bool TryAcquire(string serviceId, out TimeSpan retryAfter)
    {
        lock (_lock)
        {
            var now = _clock();
            var s = GetState(serviceId);
            if (s.Health == ServiceHealthState.Open)
            {
                if (now < s.OpenUntil)
                {
                    retryAfter = s.OpenUntil - now;
                    return false;
                }
                // 冷却结束：放行探测请求（并发参数下可能同时放行，首个成功即恢复，失败重新打开）
                s.Health = ServiceHealthState.HalfOpen;
            }
            retryAfter = TimeSpan.Zero;
            return true;
        }
    }

    public void RecordSuccess(string serviceId)
    {
        lock (_lock)
        {
            var s = GetState(serviceId);
            s.Health = ServiceHealthState.Closed;
            s.Failures = 0;
            s.ConsecutiveOpens = 0;
            s.LastError = "";
        }
    }

    public void RecordFailure(string serviceId, string? error = null)
    {
        lock (_lock)
        {
            var now = _clock();
            var s = GetState(serviceId);
            s.Failures++;
            s.LastError = error ?? "";
            s.LastFailureAt = now;
            if (s.Health == ServiceHealthState.HalfOpen || s.Failures >= Math.Max(1, FailureThreshold))
            {
                s.ConsecutiveOpens++;
                double factor = Math.Pow(2, Math.Min(s.ConsecutiveOpens - 1, 8));
                var cooldown = TimeSpan.FromMilliseconds(Math.Min(
                    BaseCooldown.TotalMilliseconds * factor, MaxCooldown.TotalMilliseconds));
                s.OpenUntil = now + cooldown;
                s.Health = ServiceHealthState.Open;
            }
        }
    }

    /// <summary>手动重试 / 修改配置后解除熔断。</summary>
    public void Reset(string serviceId)
    {
        lock (_lock) _states.Remove(serviceId);
    }

    /// <summary>当前状态快照（供界面展示与测试）。</summary>
    public (ServiceHealthState State, int Failures, TimeSpan RetryAfter, string LastError) GetSnapshot(string serviceId)
    {
        lock (_lock)
        {
            if (!_states.TryGetValue(serviceId, out var s))
                return (ServiceHealthState.Closed, 0, TimeSpan.Zero, "");
            var remaining = s.Health == ServiceHealthState.Open
                ? (s.OpenUntil > _clock() ? s.OpenUntil - _clock() : TimeSpan.Zero)
                : TimeSpan.Zero;
            return (s.Health, s.Failures, remaining, s.LastError);
        }
    }

    private State GetState(string id)
    {
        if (!_states.TryGetValue(id, out var s))
        {
            s = new State();
            _states[id] = s;
        }
        return s;
    }
}
