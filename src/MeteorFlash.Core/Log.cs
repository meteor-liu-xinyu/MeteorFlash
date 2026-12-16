namespace MeteorFlash.Core;

/// <summary>无第三方依赖的轻量滚动文件日志（约 512KB 轮转，最多保留 2 个）。</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _path;
    private const long MaxBytes = 512 * 1024;

    public static string LogDirectory
    {
        get
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MeteorFlash", "logs");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string Path
    {
        get
        {
            if (_path != null) return _path;
            _path = System.IO.Path.Combine(LogDirectory, "app.log");
            return _path;
        }
    }

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);

    public static void Error(string msg, Exception? ex = null) =>
        Write("ERROR", ex == null ? msg : $"{msg}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                var p = Path;
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    var old = p + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(p, old);
                }
                File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }
}
