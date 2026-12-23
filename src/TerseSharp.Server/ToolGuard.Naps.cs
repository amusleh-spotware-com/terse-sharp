using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string SleepReason = "TerseSharp guard: a bare 'sleep' of more than 2 s is not how you wait. Background work notifies you: Bash(run_in_background: true) and Agent(run_in_background: true) both re-invoke you when they finish. If you need the result to continue and have nothing else to do, END THE TURN. A longer pause is allowed only inside a loop that also detects the process dying: while :; do kill -0 \"$PID\" || break; sleep 1; done";

    private const string PowerShellSleepReason = "TerseSharp guard: a bare Start-Sleep of more than 2 s is not how you wait. For a process, Wait-Process -Id <pid> -Timeout 15 returns as soon as it exits. Background work notifies you when it finishes, so if you need its result and have nothing else to do, END THE TURN. A longer pause is allowed only inside a loop that also detects the process ending: while (-not $p.HasExited) { Start-Sleep -Milliseconds 500 }";

    private static GuardVerdict Napping() => new(true, SleepReason) { Nap = SleepReason };

    private static GuardVerdict PowerShellNap(string command) => new(true, PowerShellSleepReason, StoppedProcess().Match(command) switch
    {
        { Success: false } => null,
        { Groups: [_, { ValueSpan: ['-', ..] } named, ..] } => "Wait-Process " + named.Value + " -Timeout 15",
        var stopped => "Wait-Process -Id " + stopped.Groups[1].Value + " -Timeout 15",
    })
    {
        Nap = PowerShellSleepReason,
    };

    private static bool IsNap(GuardVerdict verdict) => verdict.Reason is SleepReason;

    private static bool Sleeping(string command)
    {
        var masked = Masked(command);
        var segments = Segments(masked);
        var looped = Array.Exists(Tokens(masked), IsLoopKeyword);
        var naps = Array.FindAll(looped ? AfterLoop(segments) : segments, IsSleepCall);

        return !Pause.Brief([.. naps.Select(Command)]) || (!looped && HostedSleep(command));
    }

    private static string[] AfterLoop(string[] segments) => Array.FindLastIndex(segments, Closes) is var closed and >= 0 ? segments[(closed + 1)..] : [];

    private static bool IsLoopKeyword(string token) => LoopKeywords.Contains(Bare(token), StringComparer.OrdinalIgnoreCase);

    private static bool HostedSleep(string command)
    {
        var tokens = Tokens(command.Replace(";", " ; ", StringComparison.Ordinal).Replace("\n", " ; ", StringComparison.Ordinal));

        return Array.Exists(tokens, IsPowerShellHost)
            && !Array.Exists(tokens, IsLoopKeyword)
            && !Pause.Brief([.. SleepCalls(tokens)]);
    }

    private static IEnumerable<string[]> SleepCalls(string[] tokens) => tokens
        .Index()
        .Where(static entry => SleepToken(entry.Item))
        .Select(entry => tokens[entry.Index..].TakeWhile(static token => token is not (";" or "|" or "&&" or "||")).ToArray());

    [GeneratedRegex(@"\bStop-Process\s+(-(?:Id|Name)\s+[^\s;|]+|\$\w+|\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex StoppedProcess();
}
