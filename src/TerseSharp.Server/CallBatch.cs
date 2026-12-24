using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

internal readonly record struct RequestedCall(string Tool, JsonObject Arguments);

internal static class CallBatch
{
    public const string Name = "batch";
    public const int MaxCalls = 25;

    private const string ToolKey = "tool";
    private const string ArgumentsKey = "arguments";
    private const string Remedy = "pass --json '[{\"tool\": \"read_text\", \"arguments\": {\"path\": \"README.md\"}}, {\"tool\": \"changed_files\"}]', or --json @<file> or --json - holding that array";

    public static Result<RequestedCall[]> Parsed(string? json)
    {
        try
        {
            return (json is { Length: > 0 } ? JsonNode.Parse(json) : null) switch
            {
                JsonArray { Count: > 0 and <= MaxCalls } calls => Calls(calls),
                JsonArray calls => Refused(string.Create(CultureInfo.InvariantCulture, $"a batch takes 1 to {MaxCalls} calls, not {calls.Count}")),
                _ => Refused("--json of a batch is not a JSON array"),
            };
        }
        catch (JsonException exception)
        {
            return Refused("--json did not parse: " + exception.Message);
        }
    }

    public static string Heading(int index, int count, string tool) =>
        string.Create(CultureInfo.InvariantCulture, $"call {index + 1}/{count} {tool}");

    private static Result<RequestedCall[]> Calls(JsonArray calls)
    {
        var parsed = new RequestedCall[calls.Count];

        for (var index = 0; index < parsed.Length; index++)
        {
            if (Problem(calls[index]) is { } problem)
                return Refused(string.Create(CultureInfo.InvariantCulture, $"call {index + 1} {problem}"));

            parsed[index] = Call(calls[index]!.AsObject());
        }

        return Result.Ok(parsed);
    }

    private static RequestedCall Call(JsonObject call) =>
        new(call[ToolKey]!.GetValue<string>(), call[ArgumentsKey] as JsonObject ?? []);

    private static string? Problem(JsonNode? node) => node switch
    {
        JsonObject call when Stray(call) is { } stray => "carries '" + stray + "' beside tool and arguments - a tool's own parameters go inside arguments",
        JsonObject call when call[ToolKey]?.GetValueKind() is not JsonValueKind.String => "names no tool",
        JsonObject call when call[ArgumentsKey] is not (null or JsonObject) => "has arguments that are not a JSON object",
        JsonObject => null,
        _ => "is not a JSON object",
    };

    private static string? Stray(JsonObject call) =>
        call.Select(static property => property.Key).FirstOrDefault(static key => key is not (ToolKey or ArgumentsKey));

    private static Result<RequestedCall[]> Refused(string message) => Result.Fail<RequestedCall[]>(Errors.Invalid(message, Remedy));
}
