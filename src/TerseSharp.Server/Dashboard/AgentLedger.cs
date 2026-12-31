using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal static class AgentLedger
{
    public static ImmutableArray<IndexedCall> Settled(ImmutableArray<IndexedCall> calls, ImmutableArray<AgentEvent> agents, DateTimeOffset cleared)
    {
        var owners = Owners(agents);
        var compactions = new Queue<AgentEvent>(agents.Where(static entry => entry.Compacted).OrderBy(static entry => entry.At));
        var credits = new AgentCredits(Forgotten(calls, agents, cleared));
        var settled = ImmutableArray.CreateBuilder<IndexedCall>(calls.Length);

        foreach (var entry in calls)
        {
            while (compactions.TryPeek(out var next) && next.At <= entry.Call.At)
                credits.Forget(compactions.Dequeue());

            settled.Add(entry.Call.Files.IsEmpty ? Unread(entry) : Read(entry, credits, owners.GetValueOrDefault(entry.Call.CallId ?? string.Empty)));
        }

        return settled.MoveToImmutable();
    }

    private static IEnumerable<AgentEvent> Forgotten(ImmutableArray<IndexedCall> calls, ImmutableArray<AgentEvent> agents, DateTimeOffset cleared)
    {
        var stored = calls.Select(static entry => entry.Call.CallId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var first = calls is [var oldest, ..] ? oldest.Call.At : cleared;
        var hour = first.UtcDateTime.Date.AddHours(first.UtcDateTime.Hour);
        var kept = agents.Any(agent => agent.At.UtcDateTime < hour) ? new(hour.AddHours(1), TimeSpan.Zero) : first;
        var whole = kept > cleared ? kept : cleared;

        return agents.Where(agent => agent.At < whole && agent.Calls.Any(call => !stored.Contains(call)));
    }

    private static Dictionary<string, AgentEvent> Owners(ImmutableArray<AgentEvent> agents)
    {
        Dictionary<string, AgentEvent> owners = [with(StringComparer.Ordinal)];

        foreach (var agent in agents)
        {
            foreach (var call in agent.Calls)
                owners[call] = agent;
        }

        return owners;
    }

    private static IndexedCall Unread(IndexedCall entry) => SavingsLedger.ReadsFiles(entry.Call.Tool)
        ? entry with { Call = entry.Call with { BaselineCharacters = null, BaselineTokens = null, RoundTrips = 0 } }
        : entry;

    private static IndexedCall Read(IndexedCall entry, AgentCredits credits, AgentEvent? owner)
    {
        if (owner is null)
            credits.Unowned(entry.Call);

        return owner is not null && credits.Settled(entry.Call, owner) is { } reading
            ? entry with { Call = entry.Call with { BaselineCharacters = reading.Taken.Characters, BaselineTokens = reading.Taken.Tokens, RoundTrips = reading.RoundTrips - 1 } }
            : Unread(entry) with { Unattributed = true };
    }
}
