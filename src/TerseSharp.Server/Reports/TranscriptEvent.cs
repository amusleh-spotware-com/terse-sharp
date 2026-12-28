using System.Text.Json;

namespace TerseSharp.Server.Reports;

internal abstract record TranscriptEvent
{
    private TranscriptEvent()
    {
    }

    public sealed record Called(string Id, string Name) : TranscriptEvent;

    public sealed record Answered(string Id, string Text) : TranscriptEvent;

    public sealed record Said(bool ByUser, string Text) : TranscriptEvent;

    public static IEnumerable<TranscriptEvent> Read(JsonElement record) => (Field(record, "type"), Content(record)) switch
    {
        ("assistant", { } content) => Blocks(content, byUser: false),
        ("user", { } content) when IsHarness(record) => Blocks(content, byUser: true).Where(entry => entry is not Said),
        ("user", { } content) => Blocks(content, byUser: true),
        _ => [],
    };

    public static string? Field(JsonElement element, string name) =>
        element.ValueKind is JsonValueKind.Object && element.TryGetProperty(name, out var field) && field.ValueKind is JsonValueKind.String
            ? field.GetString()
            : null;

    private static JsonElement? Content(JsonElement record) =>
        record.TryGetProperty("message", out var message) && message.ValueKind is JsonValueKind.Object && message.TryGetProperty("content", out var content)
            ? content
            : null;

    private static bool IsHarness(JsonElement record) => IsTrue(record, "isMeta") || IsTrue(record, "isCompactSummary");

    private static bool IsTrue(JsonElement record, string name) =>
        record.TryGetProperty(name, out var flag) && flag.ValueKind is JsonValueKind.True;

    private static IEnumerable<TranscriptEvent> Blocks(JsonElement content, bool byUser) => content.ValueKind switch
    {
        JsonValueKind.String => [new Said(byUser, content.GetString() ?? string.Empty)],
        JsonValueKind.Array => content.EnumerateArray().Select(block => Block(block, byUser)).OfType<TranscriptEvent>(),
        _ => [],
    };

    private static TranscriptEvent? Block(JsonElement block, bool byUser) => Field(block, "type") switch
    {
        "tool_use" when Field(block, "id") is { } id && Field(block, "name") is { } name => new Called(id, name),
        "tool_result" when Field(block, "tool_use_id") is { } id => new Answered(id, Opening(block)),
        "text" when Field(block, "text") is { } text => new Said(byUser, text),
        _ => null,
    };

    private static string Opening(JsonElement block)
    {
        if (!block.TryGetProperty("content", out var content))
            return string.Empty;

        return content.ValueKind switch
        {
            JsonValueKind.String => content.GetString() ?? string.Empty,
            JsonValueKind.Array => content.EnumerateArray().Select(part => Field(part, "text")).FirstOrDefault(text => text is not null) ?? string.Empty,
            _ => string.Empty,
        };
    }
}
