using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal enum TargetUnit
{
    DistinctName,
    Entry,
    Line,
}

internal sealed record TargetBatch(string Parameter, int Most = int.MaxValue, TargetUnit Unit = TargetUnit.DistinctName)
{
    private const string NamedBy = "path";
    private const string LinesOf = "entries";

    public string Single { get; init; } = string.Empty;

    public int Targets(IDictionary<string, JsonElement> arguments) =>
        arguments.TryGetValue(Parameter, out var batch) ? Math.Min(Most, Counted(batch, arguments)) : 0;

    private int Counted(JsonElement batch, IDictionary<string, JsonElement> arguments) => (Unit, batch.ValueKind) switch
    {
        (TargetUnit.DistinctName, JsonValueKind.Array) => Distinct(batch, arguments),
        (TargetUnit.Entry, JsonValueKind.Array) => batch.GetArrayLength(),
        (TargetUnit.Line, JsonValueKind.Array) => batch.EnumerateArray().Sum(static file => Lines(Text(file, LinesOf))),
        (TargetUnit.Line, JsonValueKind.String) => Lines(batch.GetString()),
        _ => 0,
    };

    private int Distinct(JsonElement batch, IDictionary<string, JsonElement> arguments)
    {
        HashSet<string> names = [with(StringComparer.Ordinal)];

        if (arguments.TryGetValue(Single, out var single))
            Add(names, Name(single));

        foreach (var entry in batch.EnumerateArray())
            Add(names, Name(entry));

        return names.Count;
    }

    private static void Add(HashSet<string> names, string? name)
    {
        if (!name.AsSpan().IsWhiteSpace())
            names.GetAlternateLookup<ReadOnlySpan<char>>().Add(name.AsSpan().Trim());
    }

    private static string? Name(JsonElement target) => target.ValueKind is JsonValueKind.String ? target.GetString() : Text(target, NamedBy);

    private static string? Text(JsonElement entry, string property) =>
        entry.ValueKind is JsonValueKind.Object && entry.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    private static int Lines(ReadOnlySpan<char> text)
    {
        var lines = 0;

        foreach (var line in text.EnumerateLines())
            lines += line.IsWhiteSpace() ? 0 : 1;

        return lines;
    }
}
