using System.Text.Json;

public static class PermissionMatrix
{
    public static readonly string[] Roles = ["admin", "manager", "user", "guest"];

    public static readonly Dictionary<string, Dictionary<string, string[]>> Apis = new()
    {
        ["orders"] = new()
        {
            ["read"]   = ["admin", "manager", "user"],
            ["create"] = ["admin", "manager", "user"],
            ["update"] = ["admin", "manager"],
            ["delete"] = ["admin"]
        },
        ["products"] = new()
        {
            ["read"]   = ["admin", "manager", "user", "guest"],
            ["create"] = ["admin", "manager"],
            ["update"] = ["admin", "manager"],
            ["delete"] = ["admin"]
        },
        ["payments"] = new()
        {
            ["read"]   = ["admin"],
            ["create"] = ["admin"],
            ["refund"] = ["admin"]
        }
    };

    public static string Describe() =>
        JsonSerializer.Serialize(Apis, new JsonSerializerOptions { WriteIndented = true });
}