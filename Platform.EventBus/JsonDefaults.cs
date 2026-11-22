using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platform.EventBus;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static T Read<T>(ReadOnlyMemory<byte> body) where T : class
        => JsonSerializer.Deserialize<T>(body.Span, Options) ?? throw new JsonException("Empty message");
}

public sealed class PermanentMessageException(string message, Exception? inner = null)
    : Exception(message, inner);