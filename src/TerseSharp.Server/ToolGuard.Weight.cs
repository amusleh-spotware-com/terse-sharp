namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] PatchFlags = ["-p", "-u", "--patch", "--patch-with-stat", "--patch-with-raw"];

    private static GuardVerdict Weighed(GuardVerdict verdict, string segment, string whole, string? cwd) => verdict.Denied
        ? verdict with { Weight = (GuardWeight)Math.Min((int)InsideWeight(whole, cwd), (int)Weight(segment, cwd)) }
        : verdict;

    private static GuardWeight Weight(string segment, string? cwd) => Command(segment) switch
    {
        [] => GuardWeight.Firm,
        [var driver, ..] command when Driver(driver).Equals("git", StringComparison.OrdinalIgnoreCase) => GitWeight(segment, command),
        _ when !IsTextRead(segment) => GuardWeight.Firm,
        var command when Scratched(segment, cwd) => Mutates(segment, command) ? GuardWeight.Firm : GuardWeight.Plain,
        var command when Alters(segment, command) => GuardWeight.Firm,
        var command => StdoutFile(segment) is null ? TextWeight(segment, command) : GuardWeight.Plain,
    };

    private static GuardWeight GitWeight(string segment, string[] command) => (StdoutFile(segment) ?? OutputFile(command)) switch
    {
        not null => GuardWeight.Firm,
        _ when IsCheapGit(segment, command) => GuardWeight.Cheap,
        _ => GuardWeight.Read,
    };

    private static bool IsCheapGit(string segment, string[] command) => Scan(command, 1, GitGlobals) switch
    {
        "status" or "ls-files" or "ls-remote" or "tag" or "describe" => true,
        "log" => !Array.Exists(command, static token => PatchFlags.Contains(token, StringComparer.Ordinal)),
        "diff" => Counting(segment) || command.Contains("--quiet", StringComparer.Ordinal),
        "show" => Counting(segment) && Showing(command) is "show",
        _ => false,
    };

    private static GuardWeight TextWeight(string segment, string[] command) => Driver(command[0]) switch
    {
        "wc" => GuardWeight.Cheap,
        var driver when ListCommands.Contains(driver, StringComparer.OrdinalIgnoreCase) => GuardWeight.Cheap,
        _ when Covered(segment) => GuardWeight.Read,
        "sed" when TextKind(segment) is "Edit" || !Array.Exists(command, PrintsOnDemand) => GuardWeight.Read,
        _ => GuardWeight.Cheap,
    };

    private static bool PrintsOnDemand(string token) => token is "--quiet" or "--silent" || ShortFlags(token, 'n');
}
