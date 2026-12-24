namespace TerseSharp.Server;

internal static class GuardReach
{
    private const string ProjectVariable = "CLAUDE_PROJECT_DIR";
    private const string Reconnect = "reconnect it with /mcp";

    public static async Task<GuardVerdict> JudgedAsync(GuardVerdict verdict, string? cwd, string home, CancellationToken cancellationToken)
    {
        if (!verdict.Denied || OnlyNaps(verdict))
            return verdict;

        string?[] candidates = [cwd, Environment.GetEnvironmentVariable(ProjectVariable), Environment.CurrentDirectory];
        string[] directories = [.. candidates.OfType<string>().Where(static directory => Path.IsPathFullyQualified(directory))];

        return Adjusted(verdict, await ServerPresence.ReachAsync(home, directories, cancellationToken).ConfigureAwait(false));
    }

    internal static GuardVerdict Adjusted(GuardVerdict verdict, ServerReach reach) => (reach, verdict.Nap) switch
    {
        (ServerReach.Absent, { } nap) => new GuardVerdict(true, nap) { Nap = nap },
        (ServerReach.Absent, _) => new GuardVerdict(false, "terse-sharp is not connected, so its guard let this call through. Built-in tools are allowed until it answers again; " + Reconnect + ". Until then terse call batch --workspace <solution> --json @<file> runs up to 25 tool calls after one load."),
        (ServerReach.Elsewhere, _) => verdict with { Reason = verdict.Reason + " No connected terse-sharp server was started in this directory: if its tools are missing here, " + Reconnect + "." },
        _ => verdict,
    };

    private static bool OnlyNaps(GuardVerdict verdict) => string.Equals(verdict.Reason, verdict.Nap, StringComparison.Ordinal);
}
