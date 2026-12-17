using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeteorFlash.Core.Offline;

public sealed class OfflineRequest
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("method")] public string Method { get; set; } = "translate";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("from")] public string From { get; set; } = "en";
    [JsonPropertyName("to")] public string To { get; set; } = "zh_cn";
    /// <summary>束宽：1 = 贪心解码，>1 = beam search（2 / 4）。</summary>
    [JsonPropertyName("beam")] public int Beam { get; set; } = 1;
}

public sealed class OfflineResponse
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("type")] public string Type { get; set; } = "result";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("error")] public string Error { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";

    public static OfflineResponse Ok(long id, string text) =>
        new() { Id = id, Type = "result", Text = text };

    public static OfflineResponse Err(long id, string code, string error) =>
        new() { Id = id, Type = "error", Code = code, Error = error };
}

public static class OfflineProtocol
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public const string PipePrefix = "MeteorFlash-offline-";
    public const string HostExeName = "MeteorFlash.OfflineHost.exe";
}
