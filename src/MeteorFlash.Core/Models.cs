namespace MeteorFlash.Core;

public enum ResultStatus
{
    Pending,
    Running,
    Success,
    Error,
    /// <summary>当前未联网，已跳过该在线服务（不发请求，不算失败）。</summary>
    Offline,
}

public enum ResultKind
{
    Text,
    Dictionary,
}

public sealed class DictionaryEntry
{
    public string Word { get; set; } = "";
    public string Phonetic { get; set; } = "";
    public List<string> Translations { get; set; } = new();
    public string Definition { get; set; } = "";
    public string Pos { get; set; } = "";
    public string Tags { get; set; } = "";
    public string Exchange { get; set; } = "";
    public int Collins { get; set; }
    public int Oxford { get; set; }
}

public sealed class ServiceResult
{
    public string ServiceId { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public ResultStatus Status { get; set; } = ResultStatus.Pending;
    public ResultKind Kind { get; set; } = ResultKind.Text;
    public string Text { get; set; } = "";
    public string Error { get; set; } = "";
    public long ElapsedMs { get; set; }
    public DictionaryEntry? Dictionary { get; set; }
    /// <summary>该结果来自本地内存缓存（非本次服务请求）。</summary>
    public bool FromCache { get; set; }

    public static ServiceResult Running(string id, string name) =>
        new() { ServiceId = id, ServiceName = name, Status = ResultStatus.Running };

    public static ServiceResult Fail(string id, string name, string error, long ms = 0) =>
        new() { ServiceId = id, ServiceName = name, Status = ResultStatus.Error, Error = error, ElapsedMs = ms };

    public static ServiceResult Offline(string id, string name, string message = "当前未联网，已跳过在线请求") =>
        new() { ServiceId = id, ServiceName = name, Status = ResultStatus.Offline, Error = message };
}
