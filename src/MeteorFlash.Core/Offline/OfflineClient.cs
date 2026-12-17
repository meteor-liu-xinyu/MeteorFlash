using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace MeteorFlash.Core.Offline;

/// <summary>
/// 主进程侧的离线引擎客户端：首次需要时拉起 MeteorFlash.OfflineHost.exe，
/// 通过命名管道发送请求（JSON 行协议）；子进程空闲后自行退出，下次请求再拉起。
/// </summary>
public sealed class OfflineClient : IAsyncDisposable
{
    private readonly string _hostPath;
    private readonly string _modelsDir;
    private readonly int _idleMinutes;
    private readonly string _pipeName;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Process? _process;
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private long _nextId;

    public OfflineClient(string modelsDir, string? hostPath = null, int idleMinutes = 3)
    {
        _modelsDir = modelsDir;
        _hostPath = hostPath ?? Path.Combine(AppContext.BaseDirectory, OfflineProtocol.HostExeName);
        _idleMinutes = Math.Max(1, idleMinutes);
        _pipeName = OfflineProtocol.PipePrefix + Environment.ProcessId;
    }

    public bool HostExists => File.Exists(_hostPath);
    public string ModelsDirectory => _modelsDir;

    /// <summary>完整离线翻译所需模型是否已就位（en↔zh 双向均有 encoder 与任一 decoder）。</summary>
    public bool ModelsAvailable
    {
        get
        {
            try
            {
                foreach (var dir in new[] { "en-zh", "zh-en" })
                {
                    var d = Path.Combine(_modelsDir, dir);
                    if (!File.Exists(Path.Combine(d, "encoder_model_quantized.onnx"))) return false;
                    if (!File.Exists(Path.Combine(d, "decoder_model_merged_quantized.onnx")) &&
                        !File.Exists(Path.Combine(d, "decoder_model_quantized.onnx"))) return false;
                }
                return true;
            }
            catch { return false; }
        }
    }

    public async Task<OfflineResponse> TranslateAsync(string text, string from, string to, CancellationToken ct, int beamSize = 1)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var req = new OfflineRequest
            {
                Id = Interlocked.Increment(ref _nextId),
                Method = "translate",
                Text = text,
                From = from,
                To = to,
                Beam = Math.Clamp(beamSize, 1, 4),
            };

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    await EnsureConnectedAsync(ct).ConfigureAwait(false);
                    await _writer!.WriteLineAsync(JsonSerializer.Serialize(req, OfflineProtocol.Json)).ConfigureAwait(false);
                    await _writer.FlushAsync(ct).ConfigureAwait(false);

                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                    while (true)
                    {
                        var line = await _reader!.ReadLineAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
                        if (line == null) throw new IOException("离线工作进程已断开连接");
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        OfflineResponse? resp;
                        try { resp = JsonSerializer.Deserialize<OfflineResponse>(line, OfflineProtocol.Json); }
                        catch { continue; }
                        if (resp == null || resp.Id != req.Id) continue;
                        return resp;
                    }
                }
                catch (OperationCanceledException)
                {
                    Reset();
                    throw;
                }
                catch (Exception ex) when (attempt == 0 && !ct.IsCancellationRequested &&
                                           (ex is IOException or ObjectDisposedException or InvalidOperationException))
                {
                    // 宿主空闲退出或旧管道失效：丢弃这条管道，重连后重试一次（翻译请求幂等）
                    Log.Warn("离线管道已失效，正在重连: " + ex.Message);
                    Reset();
                }
                catch
                {
                    Reset();
                    throw;
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        // 宿主可能已空闲退出而客户端管道尚未感知：进程已退出时直接重连
        if (_pipe != null && _pipe.IsConnected && _process is { HasExited: false }) return;

        if (!HostExists)
            throw new FileNotFoundException("未找到离线工作进程 " + OfflineProtocol.HostExeName);

        Reset();

        var psi = new ProcessStartInfo
        {
            FileName = _hostPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        psi.ArgumentList.Add("--pipe");
        psi.ArgumentList.Add(_pipeName);
        psi.ArgumentList.Add("--models");
        psi.ArgumentList.Add(_modelsDir);
        psi.ArgumentList.Add("--idle");
        psi.ArgumentList.Add(_idleMinutes.ToString());

        _process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动离线工作进程");
        _process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data)) Log.Warn("[OfflineHost] " + e.Data);
        };
        _process.BeginErrorReadLine();

        var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            await pipe.ConnectAsync(cts.Token).ConfigureAwait(false);
        }
        _pipe = pipe;
        _reader = new StreamReader(pipe, new UTF8Encoding(false), false, 8192, leaveOpen: true);
        _writer = new StreamWriter(pipe, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = false };
    }

    private void Reset()
    {
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
        _reader = null;
        _writer = null;
        try
        {
            if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true);
        }
        catch { }
        _process?.Dispose();
        _process = null;
    }

    public ValueTask DisposeAsync()
    {
        Reset();
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}
