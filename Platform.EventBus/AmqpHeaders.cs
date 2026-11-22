using System.Text;

namespace Platform.EventBus;

public static class AmqpHeaders
{
    public static string? Read(IDictionary<string, object?>? headers, string key)
    {
        if (headers is null || !headers.TryGetValue(key, out var v)) return null;
        return v switch
        {
            null => null,
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string s => s,
            _ => v.ToString()
        };
    }
}