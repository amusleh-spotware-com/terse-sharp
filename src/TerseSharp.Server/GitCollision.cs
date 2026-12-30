namespace TerseSharp.Server;

internal static class GitCollision
{
    public static async Task<ProcessRun> RetriedAsync(Func<Task<ProcessRun>> read)
    {
        var first = await read().ConfigureAwait(false);

        return IsShortRead(first) ? await read().ConfigureAwait(false) : first;
    }

    public static bool IsShortRead(ProcessRun run) =>
        run is { TimedOut: false, Stopped: false, ExitCode: not 0 } && run.StandardError.Contains("short read", StringComparison.Ordinal);

    public static TerseError Refusal(string reported) => new(
        TerseErrorCode.FileLocked,
        "another program was rewriting a file each time git read it, in two runs: " + reported,
        "retry the same call once that program is done writing - the arguments were fine");
}
