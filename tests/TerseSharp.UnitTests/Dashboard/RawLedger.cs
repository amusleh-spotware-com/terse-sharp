using System.Text.Json.Nodes;

namespace TerseSharp.UnitTests.Dashboard;

internal static class RawLedger
{
    private const long Page = 25_000;

    public static IReadOnlyList<string> Settled(IReadOnlyList<string> lines)
    {
        RawLine[] events = [.. lines.Select(static line => new RawLine(JsonNode.Parse(line) as JsonObject ?? [])).OrderBy(static entry => entry.At)];
        var owners = events.SelectMany(static entry => entry.Calls.Select(call => (Call: call, Agent: entry))).ToDictionary(static pair => pair.Call, static pair => pair.Agent, StringComparer.Ordinal);
        List<Use> uses = [];
        List<string> settled = [];

        foreach (var entry in events)
        {
            uses.RemoveAll(use => entry.Has("compacted") && string.Equals(use.Reader, entry.Reader, StringComparison.Ordinal));

            var owner = owners.GetValueOrDefault(entry.Text("callId"));
            Use[] added = entry.IsRead ? [.. Added(entry, owner, uses)] : [];

            if (!entry.Says("kind", "agent"))
                settled.Add(entry.IsRead ? entry.Settled(IsKnown(entry, owner, uses), added.Sum(static use => use.Tokens), added.Sum(static use => use.Trips) - 1) : entry.ToString());

            uses.AddRange(added);
        }

        return settled;
    }

    private static bool IsKnown(RawLine call, RawLine? owner, List<Use> uses) => owner is not null && !call.Files.Any(file => IsDoubtful(call, owner, file.Key, uses));

    private static bool IsDoubtful(RawLine call, RawLine owner, string file, List<Use> uses)
    {
        string[] readers = [.. uses.Where(use => string.Equals(use.File, file, StringComparison.Ordinal)).Select(static use => use.Reader)];
        var isPerhapsSeen = readers.Contains(call.Unknown, StringComparer.Ordinal) || (owner.Has("forked") && Array.Exists(readers, reader => reader.StartsWith(owner.Text("session") + "/", StringComparison.Ordinal)));

        return isPerhapsSeen && !readers.Contains(owner.Reader, StringComparer.Ordinal);
    }

    private static IEnumerable<Use> Added(RawLine call, RawLine? owner, List<Use> uses)
    {
        if (owner is null)
            return call.Files.Select(file => new Use(call.Unknown, file.Key, 0, 0, Continues: false));

        var isKnown = IsKnown(call, owner, uses);

        return Charged(call, owner.Reader, uses).Where(use => isKnown || !IsPart(call, use.File));
    }

    private static bool IsPart(RawLine call, string file) => call.Has("partial") || call.IsClipped(file);

    private static IEnumerable<Use> Charged(RawLine call, string reader, List<Use> uses)
    {
        foreach (var (file, size) in call.Files)
        {
            Use[] before = [.. uses.Where(use => string.Equals(use.Reader, reader, StringComparison.Ordinal) && string.Equals(use.File, file, StringComparison.Ordinal))];
            var spent = before.Sum(static use => use.Tokens);
            var open = (call.Has("partial") ? size : Math.Min(size, Page)) - spent;
            var taken = Math.Min(IsPart(call, file) ? call.Returned(file) : long.MaxValue, Math.Max(0, open));
            var isPaged = call.IsClipped(file) || before is [.., { Continues: true }];

            yield return new(reader, file, taken, isPaged ? Pages(spent + taken) - Pages(spent) : Math.Min(1, taken), call.IsClipped(file));
        }
    }

    private static long Pages(long tokens) => (long)Math.Ceiling(tokens / (double)Page);

    private sealed record Use(string Reader, string File, long Tokens, long Trips, bool Continues);
}
