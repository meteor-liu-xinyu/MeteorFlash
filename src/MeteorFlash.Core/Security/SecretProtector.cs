using System.Runtime.InteropServices;
using System.Text;

namespace MeteorFlash.Core.Security;

/// <summary>
/// 凭据静态加密：使用 Windows DPAPI（当前用户范围）保护 API Key / Secret Key，
/// 只允许同一 Windows 用户在同机解密，不依赖额外安装或主密码。
/// 密文以 <see cref="Prefix"/> 开头；读取不以该前缀开头的旧值视为历史明文，兼容迁移。
/// </summary>
public static class SecretProtector
{
    public const string Prefix = "dpapi:";

    // 固定附加熵，避免与其它使用 DPAPI 的程序密文被简单互换；不是密钥，真正的保护来自当前用户凭据
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MeteorFlash.Secrets.v1");
    private const int CryptProtectUiForbidden = 0x1;

    public static bool IsProtected(string? value) =>
        value != null && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        if (IsProtected(plain)) return plain;
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("MeteorFlash 的凭据加密仅支持 Windows DPAPI");
        var bytes = Encoding.UTF8.GetBytes(plain);
        var cipher = Transform(bytes, protect: true);
        return Prefix + Convert.ToBase64String(cipher);
    }

    public static string Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!IsProtected(stored)) return stored; // 旧版明文配置，交给调用方保存时自动迁移
        if (!OperatingSystem.IsWindows())
        {
            Log.Warn("当前系统不支持 Windows DPAPI，无法解密已保存的凭据");
            return "";
        }
        try
        {
            var bytes = Convert.FromBase64String(stored[Prefix.Length..]);
            var plain = Transform(bytes, protect: false);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex)
        {
            // 换机 / 换用户 / 配置被拷贝时无法解密：不中断整个配置读取，仅丢失该凭据，由用户重新填写
            Log.Warn("凭据解密失败（可能更换了 Windows 用户或机器），请重新填写: " + ex.Message);
            return "";
        }
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inPtr = Marshal.AllocHGlobal(input.Length);
        var entropyPtr = Marshal.AllocHGlobal(Entropy.Length);
        DataBlob outBlob = default;
        try
        {
            Marshal.Copy(input, 0, inPtr, input.Length);
            Marshal.Copy(Entropy, 0, entropyPtr, Entropy.Length);
            var inBlob = new DataBlob { cbData = input.Length, pbData = inPtr };
            var entropyBlob = new DataBlob { cbData = Entropy.Length, pbData = entropyPtr };
            bool ok = protect
                ? CryptProtectData(ref inBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob);
            if (!ok)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),
                    protect ? "DPAPI 加密失败" : "DPAPI 解密失败");
            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            Marshal.FreeHGlobal(inPtr);
            Marshal.FreeHGlobal(entropyPtr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn, string? szDataDescr, ref DataBlob pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn, IntPtr ppszDataDescr, ref DataBlob pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
