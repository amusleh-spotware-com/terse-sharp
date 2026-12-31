using System.Text.Json;
using ModelContextProtocol;

namespace TerseSharp.Server.Dashboard;

internal enum TargetUnit
{
    DistinctName,
    Entry,
}

internal sealed record TargetBatch(string Parameter, int Most, TargetUnit Unit = TargetUnit.DistinctName)
{
    private const string NamedBy = "path";
    private const string Appended = "append";

    public string Single { get; init; } = string.Empty;

    public string[] Targets(IDictionary<string, JsonElement> arguments) => [.. (Unit is TargetUnit.Entry ? Entries(arguments) : Distinct(arguments)).Take(Most)];

    public string[] Retried(IDictionary<string, JsonElement> arguments, RejectedEdit held) => (Unit, held.Edits) switch
    {
        (TargetUnit.Entry, { } edits) => [.. HeldEdits.Landing(held.Root, edits, Edits(arguments)).Select(edit => edit.Path is { Length: > 0 } path ? path : held.Targets.FirstOrDefault(string.Empty))],
        _ when arguments.TryGetValue(Appended, out var append) && append.ValueKind is JsonValueKind.True => [.. held.Targets, .. Targets(arguments)],
        _ => [.. held.Targets.Concat(Array(arguments).Select(static entry => Text(entry, NamedBy)).OfType<string>()).Distinct(PathBoundary.Comparer)],
    };

    private JsonElement[] Array(IDictionary<string, JsonElement> arguments) =>
        arguments.TryGetValue(Parameter, out var batch) && batch.ValueKind is JsonValueKind.Array ? [.. batch.EnumerateArray()] : [];

    private FileService.TextEdit[] Edits(IDictionary<string, JsonElement> arguments) =>
        [.. Array(arguments).Select(static entry => entry.Deserialize<FileService.TextEdit>(McpJsonUtilities.DefaultOptions))];

    private IEnumerable<string> Entries(IDictionary<string, JsonElement> arguments)
    {
        var shared = arguments.TryGetValue(NamedBy, out var path) ? Name(path) : null;

        return Array(arguments).Select(entry => Name(entry) is { Length: > 0 } own ? own : shared ?? string.Empty);
    }

    private IEnumerable<string> Distinct(IDictionary<string, JsonElement> arguments)
    {
        var entries = Array(arguments);

        return entries is []
            ? []
            : entries.Select(Name).Prepend(arguments.TryGetValue(Single, out var single) ? Name(single) : null).Where(static name => !name.AsSpan().IsWhiteSpace()).Select(static name => (name ?? string.Empty).Trim()).Distinct(StringComparer.Ordinal);
    }

    private static string? Name(JsonElement target) => target.ValueKind is JsonValueKind.String ? target.GetString() : Text(target, NamedBy);

    private static string? Text(JsonElement entry, string property) =>
        entry.ValueKind is JsonValueKind.Object && entry.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
}
