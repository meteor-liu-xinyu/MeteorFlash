using System.Text;
using System.Text.Json;
using MeteorFlash.Core.Offline;

namespace MeteorFlash.OfflineHost;

/// <summary>
/// 离线工作进程：命名管道 JSON 行协议，按需启动、空闲自动退出。
/// 启动参数：--pipe <name> --models <dir> --idle <minutes>
/// </summary>
internal static class Program
{
    private static string _pipeName = "";
    private static string _modelsDir = "";
    private static int _idleMinutes = 3;
    private static volatile bool _processing;
    private static long _lastActivityTicks = Environment.TickCount64;
    private static OpusMtEngine? _engine;
    private static string _engineKey = "";

    private static void Log(string msg) => Console.Error.WriteLine($"[{DateTime.Now:HH:mm:ss}] {msg}");

    private static async Task<int> Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--pipe" when i + 1 < args.Length: _pipeName = args[++i]; break;
                case "--models" when i + 1 < args.Length: _modelsDir = args[++i]; break;
                case "--idle" when i + 1 < args.Length: _idleMinutes = Math.Max(1, int.Parse(args[++i])); break;
            }
        }
        if (string.IsNullOrEmpty(_pipeName) || string.IsNullOrEmpty(_modelsDir))
        {
            Console.Error.WriteLine("usage: MeteorFlash.OfflineHost --pipe <name> --models <dir> --idle <minutes>");
            return 2;
        }

        Log($"start pipe={_pipeName} models={_modelsDir} idle={_idleMinutes}m");

        using var cts = new CancellationTokenSource();
        _ = Task.Run(() => IdleWatchdog(cts.Token));

        try
        {
            using var server = new System.IO.Pipes.NamedPipeServerStream(
                _pipeName, System.IO.Pipes.PipeDirection.InOut, 1,
                System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
            await server.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
            Log("client connected");
            _lastActivityTicks = Environment.TickCount64;

            using var reader = new StreamReader(server, new UTF8Encoding(false), false, 8192, leaveOpen: true);
            using var writer = new StreamWriter(server, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true };

            while (!cts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;
                _lastActivityTicks = Environment.TickCount64;
                _processing = true;
                try
                {
                    var req = JsonSerializer.Deserialize<OfflineRequest>(line, OfflineProtocol.Json);
                    if (req == null) continue;
                    var resp = Handle(req);
                    if (resp != null)
                    {
                        await writer.WriteLineAsync(JsonSerializer.Serialize(resp, OfflineProtocol.Json)).ConfigureAwait(false);
                        await writer.FlushAsync().ConfigureAwait(false);
                    }
                    if (req.Method == "shutdown") break;
                }
                catch (Exception ex)
                {
                    Log("request error: " + ex.Message);
                }
                finally
                {
                    _processing = false;
                    _lastActivityTicks = Environment.TickCount64;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log("server error: " + ex);
        }
        finally
        {
            _engine?.Dispose();
            _engine = null;
        }
        Log("exit");
        return 0;
    }

    private static void IdleWatchdog(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { Task.Delay(3000, ct).Wait(ct); } catch { break; }
            if (_processing) continue;
            var idleMs = Environment.TickCount64 - _lastActivityTicks;
            if (idleMs >= _idleMinutes * 60_000L)
            {
                Log($"idle for {idleMs / 1000}s, exiting");
                Environment.Exit(0);
            }
        }
    }

    private static OfflineResponse? Handle(OfflineRequest req)
    {
        switch (req.Method)
        {
            case "ping":
                return new OfflineResponse { Id = req.Id, Type = "pong", Text = "pong" };
            case "shutdown":
                return new OfflineResponse { Id = req.Id, Type = "result", Text = "bye" };
            case "translate":
                return Translate(req);
            default:
                return OfflineResponse.Err(req.Id, "bad_method", "未知方法: " + req.Method);
        }
    }

    private static string ModelDirFor(string from, string to)
    {
        bool fromEn = from == "en";
        bool fromZh = from is "zh_cn" or "zh_tw";
        bool toEn = to == "en";
        bool toZh = to is "zh_cn" or "zh_tw";
        if (fromEn && toZh) return Path.Combine(_modelsDir, "en-zh");
        if (fromZh && toEn) return Path.Combine(_modelsDir, "zh-en");
        return "";
    }

    private static OfflineResponse Translate(OfflineRequest req)
    {
        var dir = ModelDirFor(req.From, req.To);
        if (dir.Length == 0)
            return OfflineResponse.Err(req.Id, "unsupported_lang", $"离线引擎暂不支持 {req.From} → {req.To}（当前仅 en ↔ zh）");
        if (!Directory.Exists(dir))
            return OfflineResponse.Err(req.Id, "model_missing", "离线模型未安装: " + dir);

        try
        {
            if (_engine == null || !string.Equals(_engineKey, dir, StringComparison.OrdinalIgnoreCase))
            {
                _engine?.Dispose();
                _engine = null;
                _engine = new OpusMtEngine(dir);
                _engineKey = dir;
            }
            var result = _engine.Translate(req.Text, req.From, req.To, CancellationToken.None, Math.Clamp(req.Beam, 1, 4));
            if (string.IsNullOrWhiteSpace(result))
                return OfflineResponse.Err(req.Id, "empty", "离线引擎返回空结果");
            return OfflineResponse.Ok(req.Id, result);
        }
        catch (Exception ex)
        {
            Log("translate failed: " + ex);
            return OfflineResponse.Err(req.Id, "infer_error", "离线推理失败: " + ex.Message);
        }
    }
}
