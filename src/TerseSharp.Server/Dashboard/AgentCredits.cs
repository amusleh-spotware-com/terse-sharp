using System.Runtime.InteropServices;

namespace TerseSharp.Server.Dashboard;

internal readonly record struct FileCredit(TextSize Taken, bool Continues)
{
    public long Pages => (Taken.Tokens + BuiltInRead.PageTokens - 1) / BuiltInRead.PageTokens;
}

internal readonly record struct Reading(TextSize Taken, int RoundTrips)
{
    public Reading Plus(Reading other) => new(Taken + other.Taken, RoundTrips + other.RoundTrips);
}

internal sealed class AgentCredits(IEnumerable<AgentEvent> forgotten)
{
    private readonly Dictionary<(string Conversation, string Agent), Dictionary<string, FileCredit>> read = [];
    private readonly HashSet<(string Server, string File)> unowned = [];
    private readonly HashSet<(string Conversation, string Agent)> cut = [.. forgotten.Select(static agent => (agent.Session, agent.Agent))];

    public void Forget(AgentEvent compacted)
    {
        read.Remove((compacted.Session, compacted.Agent));
        cut.Remove((compacted.Session, compacted.Agent));
    }

    public void Unowned(CallEvent call) => unowned.UnionWith(call.Files.Select(file => (call.Session, file.Key)));

    public Reading? Settled(CallEvent call, AgentEvent owner)
    {
        var own = Own(owner);
        var isKnown = !call.Files.Any(file => !own.ContainsKey(file.Key) && MayHold(call, owner, file.Key));
        var total = default(Reading);

        foreach (var file in call.Files.Where(file => isKnown || IsWhole(call, file)))
            total = total.Plus(Taken(own, file, call));

        return isKnown ? total : null;
    }

    private static bool IsWhole(CallEvent call, SeenFile file) => !call.Partial && !file.Clipped;

    private static Reading Taken(Dictionary<string, FileCredit> own, SeenFile file, CallEvent call)
    {
        var before = own.GetValueOrDefault(file.Key);
        var known = call.Partial ? file.Size : file.Size.AtMost(BuiltInRead.Page);
        var taken = (known - before.Taken.AtMost(known)).AtMost(IsWhole(call, file) ? TextSize.Unlimited : file.Returned);
        var after = new FileCredit(before.Taken + taken, file.Clipped);

        own[file.Key] = after;

        return new(taken, file.Clipped || before.Continues ? (int)(after.Pages - before.Pages) : Math.Sign(taken.Tokens));
    }

    private bool MayHold(CallEvent call, AgentEvent owner, string file) =>
        unowned.Contains((call.Session, file)) || cut.Contains((owner.Session, owner.Agent)) || MayInherit(owner, file);

    private bool MayInherit(AgentEvent owner, string file) => owner.Forked && WasReadIn(owner.Session, file);

    private bool WasReadIn(string conversation, string file) =>
        read.Any(other => string.Equals(other.Key.Conversation, conversation, StringComparison.Ordinal) && other.Value.ContainsKey(file));

    private Dictionary<string, FileCredit> Own(AgentEvent owner) =>
        CollectionsMarshal.GetValueRefOrAddDefault(read, (owner.Session, owner.Agent), out _) ??= [with(StringComparer.Ordinal)];
}
