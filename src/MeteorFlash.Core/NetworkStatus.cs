using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace MeteorFlash.Core;

/// <summary>
/// 联网检测：没有可用网络时让翻译协调器直接跳过在线服务请求，避免一堆必然会失败的网络报错。
/// 判定口径：存在一块非环回/非隧道、状态为 Up 且配置了默认网关（IPv4/IPv6）的网卡。
/// 结果缓存 1 秒，并在系统网络可用性 / 地址变化时立即失效；检测异常时保守按「在线」处理，交给实际请求判定。
/// </summary>
public static class NetworkStatus
{
    private static readonly object Gate = new();
    private static bool _cached;
    private static long _expiresAt;
    private const long CacheMs = 1000;

    /// <summary>测试 / 自检用：强制指定联网状态（null 恢复正常检测）。</summary>
    public static Func<bool>? ProbeOverride { get; set; }

    static NetworkStatus()
    {
        try
        {
            NetworkChange.NetworkAvailabilityChanged += (_, _) => Invalidate();
            NetworkChange.NetworkAddressChanged += (_, _) => Invalidate();
        }
        catch { }
    }

    public static void Invalidate()
    {
        lock (Gate) { _expiresAt = 0; }
    }

    public static bool IsOnline
    {
        get
        {
            var probe = ProbeOverride;
            if (probe != null)
            {
                try { return probe(); }
                catch { return true; }
            }
            var now = Environment.TickCount64;
            lock (Gate)
            {
                if (now < _expiresAt) return _cached;
                _cached = Probe();
                _expiresAt = now + CacheMs;
                return _cached;
            }
        }
    }

    private static bool Probe()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                var type = ni.NetworkInterfaceType;
                if (type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var gw in ni.GetIPProperties().GatewayAddresses)
                {
                    var addr = gw.Address;
                    if (addr == null || addr.Equals(IPAddress.Any) || addr.Equals(IPAddress.IPv6Any)) continue;
                    if (addr.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                        return true;
                }
            }
            return false;
        }
        catch
        {
            return true; // 检测失败不拦截，交给实际请求
        }
    }
}
