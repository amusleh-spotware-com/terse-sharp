using TerseSharp.Core;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static bool ReachesTree(string segment, string? cwd, bool fed, bool adrift)
    {
        if (!IsDotNetTree(cwd) || Unresolved(segment))
            return false;

        return Unbound(segment) || ReadsTree(segment, cwd, adrift) || Sweeps(segment, cwd, fed, adrift);
    }

    private static bool ReadsTree(string segment, string? cwd, bool adrift) =>
        Operanded(segment) && !OutsideTree(segment, cwd, adrift);

    private static bool Sweeps(string segment, string? cwd, bool fed, bool adrift)
    {
        var command = Command(segment);

        if (fed || adrift || !Recurses(command))
            return false;

        return Seeks(command) && StdoutFile(segment) is null && Array.Exists(Swept(command), operand => IsServed(cwd, operand));
    }

    private static bool Recurses(string[] command) => Driver(command[0]) switch
    {
        "rg" => !ListsFiles(command),
        "grep" or "egrep" or "fgrep" => Flagged(command, 'r', "--recursive") || Flagged(command, 'R', "--dereference-recursive"),
        _ => false,
    };

    private static bool Seeks(string[] command) =>
        Plain(command).Any() || ScriptFlagged(command) || Optioned(command, ShellOption.Pattern).Any();

    private static string[] Swept(string[] command)
    {
        string[] operands = [.. Plain(command).Skip(LeadsWithPattern(command) ? 1 : 0).Select(at => command[at])];

        return operands is [] ? ["."] : operands;
    }

    private static bool IsServed(string? cwd, string operand)
    {
        if (TreeRoot(cwd) is not { } root)
            return false;

        var full = Path.GetFullPath(Path.Combine(cwd is { Length: > 0 } ? cwd : Environment.CurrentDirectory, operand));

        return Directory.Exists(full) && PathBoundary.Contains(root, full) && !IsUnsearched(full, root);
    }

    private static bool IsUnsearched(string directory, string root) =>
        WorkspaceFiles.IsExcluded(directory, root) || WorkspaceFiles.HoldsSessionState(directory);

    private static List<string> Globs(string[] command, GuardSite site)
    {
        var named = Named(command) is { Count: > 0 } operands ? operands : ["."];
        var globs = named.ConvertAll(site.Glob);

        return globs.Exists(static glob => glob is "." or "./") ? [] : globs;
    }
}
