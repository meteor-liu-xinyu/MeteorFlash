using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeteorFlash.Core.Security;

/// <summary>
/// 设置 JSON 中凭据字段的序列化器：写出时 DPAPI 加密，读入时解密；
/// 历史明文值原样接受，配置在下次保存时自动转为密文。
/// </summary>
public sealed class ProtectedStringConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return "";
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("凭据字段必须是字符串");
        return SecretProtector.Unprotect(reader.GetString());
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(SecretProtector.Protect(value ?? ""));
    }
}
