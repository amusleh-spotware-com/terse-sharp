using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerseSharp.Server.Reports;

internal sealed partial class SessionScan(string path, DateTimeOffset since, ConcurrentDictionary<string, byte> claimed)
{
    private const string Undo = "undo_last_change";
    private const int NamedFolders = 2;

    private static readonly FrozenSet<string> Generic =
        FrozenSet.ToFrozenSet(["C:", "D:", "Users", "home", "source", "src", "repos", "projects", "work", "code", "dev", "git", "app"], StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> BuiltIns =
        FrozenSet.ToFrozenSet(["Read", "Grep", "Glob", "Edit", "MultiEdit", "Write", "Bash", "PowerShell"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> Writers = ToolGroups.Declaring("dryRun");

    private readonly Dictionary<string, Place> pending = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, int> calls = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> projects = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly List<Sighting> sightings = [];

    private string? latest;
    private string? edited;
    private Finding? refused;
    private bool active;
    private int unreadable;

    private readonly record struct Place(string Tool, long Line, DateTimeOffset At);

    public SessionFacts Facts => new(active, calls, sightings, active ? projects : [], unreadable);

    public void Read(ReadOnlyMemory<byte> line, long number)
    {
        if (line.Span.IndexOf("\"message\""u8) < 0)
            return;

        try
        {
            using var document = JsonDocument.Parse(line);

            Visit(document.RootElement, number);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            unreadable++;
        }
    }

    private void Visit(JsonElement record, long number)
    {
        if (!DateTimeOffset.TryParse(TranscriptEvent.Field(record, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) || at < since)
            return;

        if (TranscriptEvent.Field(record, "cwd") is { } directory)
            projects.UnionWith(directory.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).TakeLast(NamedFolders).Where(name => !Generic.Contains(name)));

        foreach (var entry in TranscriptEvent.Read(record))
            Apply(entry, number, at);
    }

    private void Apply(TranscriptEvent entry, long number, DateTimeOffset at)
    {
        switch (entry)
        {
            case TranscriptEvent.Called called when TerseTool(called.Name) is { } tool:
                Begin(called.Id, new(tool, number, at));
                break;
            case TranscriptEvent.Called called when refused is { } refusal && BuiltIns.Contains(called.Name):
                sightings.Add(new(refusal with { Signal = Signal.Fallback }, path, number, at));
                refused = null;
                break;
            case TranscriptEvent.Answered answered when pending.Remove(answered.Id, out var place):
                End(place, CallOutcome.Parse(answered.Text));
                break;
            case TranscriptEvent.Said said when latest is { } tool && Blames(said):
                sightings.Add(new(new(said.ByUser ? Signal.Corrected : Signal.Doubted, tool, string.Empty), path, number, at));
                break;
        }
    }

    private void Begin(string id, Place place)
    {
        active = true;

        if (!claimed.TryAdd(id, 0))
            return;

        if (place.Tool is Undo && edited is { } undone)
            sightings.Add(new(new(Signal.Undone, undone, string.Empty), path, place.Line, place.At));

        edited = place.Tool switch
        {
            Undo => null,
            var tool when Writers.Contains(tool) => tool,
            _ => edited,
        };

        CollectionsMarshal.GetValueRefOrAddDefault(calls, place.Tool, out _)++;
        pending[id] = place;
        latest = place.Tool;
        refused = null;
    }

    private void End(Place place, string outcome)
    {
        if (outcome is CallOutcome.Succeeded)
            return;

        var refusal = new Finding(Signal.Refused, place.Tool, outcome);

        sightings.Add(new(refusal, path, place.Line, place.At));
        refused = refusal;
    }

    private static bool Blames(TranscriptEvent.Said said) => !said.Text.AsSpan().TrimStart().StartsWith('<') && Blame().IsMatch(said.Text);

    private static string? TerseTool(string name) =>
        name.StartsWith("mcp__", StringComparison.Ordinal) && name.LastIndexOf("__", StringComparison.Ordinal) is var split and > 5
            && name.AsSpan(0, split).Contains("terse", StringComparison.OrdinalIgnoreCase)
            ? ToolGroups.Named(name[(split + 2)..])
            : null;

    [GeneratedRegex(@"terse[^\n]{0,120}\b(?:bug|defect|wrong|incorrect|stale|missed|misreported|silently|should have)\b|\b(?:bug|defect|wrong|incorrect|stale|missed|misreported|silently)\b[^\n]{0,120}terse", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Blame();
}
