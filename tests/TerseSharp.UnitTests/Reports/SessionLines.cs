using System.Globalization;
using System.Text.Json.Nodes;

namespace TerseSharp.UnitTests.Reports;

internal static class SessionLines
{
    public static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    public static string Call(string id, string tool, DateTimeOffset? at = null) =>
        Record("assistant", new JsonArray(new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = tool, ["input"] = new JsonObject { ["path"] = "C:/work/SecretApp/Pay.cs" } }), at);

    public static string Answer(string id, string text) =>
        Record("user", new JsonArray(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = id, ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }) }));

    public static string Agent(string text) =>
        Record("assistant", new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }));

    public static string User(string text) => Record("user", text);

    public static string Meta(string text)
    {
        var record = JsonNode.Parse(User(text))!.AsObject();

        record["isMeta"] = true;

        return record.ToJsonString();
    }

    public static string Terse(string tool) => "mcp__terse-sharp__" + tool;

    public static async Task<string> WriteAsync(string root, string name, params string[] lines)
    {
        var path = Path.Combine(root, "C--work-SecretApp", name + ".jsonl");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, string.Join('\n', lines), TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, Now.UtcDateTime);

        return path;
    }

    private static string Record(string type, JsonNode content, DateTimeOffset? at = null) => new JsonObject
    {
        ["type"] = type,
        ["timestamp"] = (at ?? Now.AddHours(-1)).ToString("O", CultureInfo.InvariantCulture),
        ["cwd"] = @"C:\work\SecretApp\",
        ["message"] = new JsonObject { ["role"] = type, ["content"] = content },
    }.ToJsonString();
}
