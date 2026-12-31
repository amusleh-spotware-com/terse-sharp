namespace TerseSharp.Dashboard.Charts;

public sealed record Definition(string Figure, string Meaning);

public static class Definitions
{
    private static readonly Definition Tokens = new("Tokens", "Always an estimate, 4% off on average. The overview says how it is made.");
    private static readonly Definition Calls = new("Calls", "Every tool call that a recording server answered. A call the client cancelled is not stored.");
    private static readonly Definition Failed = new("Failed", "Calls that answered an error, on purpose or not.");
    private static readonly Definition Out = new("Tokens out", "The text of every answer as terse sent it. What the client cuts from a long answer is not known.");
    private static readonly Definition In = new("Tokens in", "The arguments of every call as JSON, without the tool name. Refused and failed calls count too.");
    private static readonly Definition Saved = new("Tokens saved", "The built-in cost less the answer, over measured calls only. A negative number is a loss.");
    private static readonly Definition Prevented = new("Mistakes prevented", "Edits rolled back, edits rejected by policy, built-in tools blocked and unsafe calls refused, added up.");
    private static readonly Definition Warnings = new("Policy warnings", "Findings of rules that only warn. The edit landed. One edit can bring several.");
    private static readonly Definition Rejected = new("Edits rejected by policy", "Edits that a rule stopped. One edit counts once, whatever number of rules it broke; a second try counts again.");
    private static readonly Definition Security = new("Security findings", "Findings of security rules, rejected or only warned about, as far as the server named them: past 12 in one edit it only counts. Not part of the mistakes prevented.");
    private static readonly Definition Repository = new("Repositories", "A worktree or a subfolder counts as its main checkout.");
    private static readonly Definition MemoryTotal = new("Memory in use now", "Physical memory that the system reports for every running terse server, recording or not. Memory they share counts in each, their child processes in none. Not tied to the period.");
    private static readonly Definition MemoryShare = new("Memory of a repository", "The servers that have it loaded. A server with several is split by their loaded files, which is an estimate and says about. The rows add up to the total.");
    private static readonly Definition MemoryUnheld = new("No repository", "Servers with nothing loaded, and servers of an older version, which do not say what they have loaded.");
    private static readonly Definition Time = new("Time", "From the request to the answer inside the server, waiting included.");
    private static readonly Definition TimeSaved = new("Time saved", "An estimate: a run not repeated, or built-in calls that one call replaced. The overview says how it is made.");

    public static IReadOnlyList<Definition> Overview { get; } =
    [
        Tokens,
        TimeSaved with { Figure = "Time saved, estimated", Meaning = "Runs not repeated and round trips not made. The card Time saved says how each is counted." },
        In,
        Out,
        Calls,
        Prevented,
        Security,
        new("Sessions", "Runs of the terse server with a call in this period. Subagents share the run of their agent."),
        Repository,
        MemoryTotal,
        MemoryShare,
        MemoryUnheld,
        new("Median call", "Half of the calls took this long or less, and 95% took the second time or less. Waiting is included."),
        new("vs period before", "The same number of days just before. Shown only when recording reaches back that far."),
        new("Charts", "In local time. A bar marked (part) covers only a part of its hours or its day."),
    ];

    public static IReadOnlyList<Definition> CallList { get; } =
    [
        Tokens,
        new("Outcome", "Failed keeps every error. Prevented keeps rolled back, rejected and refused calls. Policy keeps calls with a finding."),
        In,
        Out,
        new("Saved", "The built-in cost less the answer. A dash means that the built-in cost is not known."),
        Time,
        TimeSaved,
    ];

    public static IReadOnlyList<Definition> Sessions { get; } =
    [
        Tokens,
        new("Last call", "The newest call of that server run in this period."),
        new("Length", "From the first to the last call in this period, not since the server started."),
        Failed,
        Prevented with { Meaning = "Edits rolled back or rejected and unsafe calls refused. Blocked built-in tools are counted per repository, not per session." },
        new("Tool list", "An estimate of what the tool descriptions cost one agent if its client loads them all. It is not taken off the saved figure, because many clients load only the tools they use."),
    ];

    public static IReadOnlyList<Definition> Repositories { get; } =
    [
        Tokens,
        Repository,
        Saved,
        Calls,
        Prevented,
        Warnings,
        MemoryTotal,
        MemoryShare,
        MemoryUnheld,
    ];

    public static IReadOnlyList<Definition> OneRepository { get; } = [Tokens, Saved, Calls, Rejected, Warnings, MemoryShare with { Figure = "Memory in use now" }];

    public static IReadOnlyList<Definition> Protection { get; } =
    [
        new("Edits rolled back", "Edits that brought a new compile error. The files stayed as they were. A second try counts again."),
        Rejected,
        Warnings,
        Security,
        new("Built-in tools blocked", "Commands and built-in calls the guard refused, or ran without the part that terse answers. One command counts once. A command that ran whole with a note does not count."),
        new("Unsafe calls refused", "Calls that named several things at once, left the repository, met a file changed meanwhile or a name already taken, or asked a read-only server to write."),
    ];
}
