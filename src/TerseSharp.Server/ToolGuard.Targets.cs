using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly SearchValues<char> Undecidable = SearchValues.Create("$`*?[{\0");

    private static readonly string[] TargetlessWords = ["analyzers", "style", "whitespace", "package"];

    private static readonly string[] ValuedOptions =
    [
        "-c", "--configuration", "-f", "--framework", "-r", "--runtime", "-o", "--output", "-v", "--verbosity", "-p", "--property",
        "-s", "--source", "--settings", "-d", "--diag", "--filter", "-l", "--logger", "-a", "--arch", "--os", "-e", "--environment",
        "--artifacts-path", "--results-directory", "--test-adapter-path", "--collect", "--version-suffix",
        "--include", "--exclude", "--severity", "--diagnostics", "--report", "--binarylog",
    ];

    internal static string? SolutionRoot(string? cwd)
    {
        var nearest = TreeRoot(cwd);

        for (var root = nearest; root is not null; root = Path.GetDirectoryName(root) is { } parent ? TreeRoot(parent) : null)
        {
            if (SolutionFile.IsSolutionFile(Marked(new DirectoryInfo(root))))
                return root;
        }

        return nearest;
    }

    private static GuardVerdict? Swapped(Stage stage, GuardSite site, bool compound, string unfenceable)
    {
        var segment = stage.Text;

        if (Replaced(segment, site.Here) is not { } subcommand || Digested(subcommand, stage.Feeds))
            return null;

        var aim = Aimed(stage, site);

        return aim is { Served: false }
            ? null
            : new GuardVerdict(
                true,
                BuildReason(segment, subcommand) + Nothing(compound, unfenceable),
                aim?.Call(BuildRouting(subcommand)) ?? BuildRouting(subcommand, segment, site),
                BuildReplacement(Diffing(subcommand, segment)));
    }

    private static GuardAim? Aimed(Stage stage, GuardSite site)
    {
        if (Command(stage.Text) is not [var driver, ..] command || Driver(driver).Equals("git", StringComparison.OrdinalIgnoreCase) || Substitutes(stage.Text))
            return null;

        var aim = ProjectOperand(command, site.Here) is { } operand ? Pointed(operand, stage, site) : Standing(stage, site);

        return aim is { Served: false } outside ? Proven(command, site, outside) : aim;
    }

    private static bool Substitutes(string text) => text.Contains("$(", StringComparison.Ordinal) || text.Contains('`');

    private static GuardAim? Standing(Stage stage, GuardSite site) =>
        stage.Adrift || !site.Entered ? null : new GuardAim(site.Folder, site.Origin);

    private static GuardAim? Pointed(string operand, Stage stage, GuardSite site)
    {
        var expanded = Expanded(operand);

        if (expanded.AsSpan().ContainsAny(Undecidable) || (stage.Adrift && !Path.IsPathRooted(expanded)))
            return null;

        return Located(site.Here, operand) is { } path ? new GuardAim(Path.GetFullPath(path), site.Origin) : null;
    }

    private static string? ProjectOperand(string[] command, string? here)
    {
        var verb = Driver(command[0]).Equals("msbuild", StringComparison.OrdinalIgnoreCase) ? 0 : Array.IndexOf(command, DotNetSubcommand(command));

        for (var index = verb + 1; index < command.Length && command[index] is not "--"; index++)
        {
            if (ValuedOptions.Contains(command[index], StringComparer.Ordinal))
                index++;
            else if (!Switches(command[index]) && NamesTarget(command[index], here))
                return TakesUnknownValue(command[index - 1]) ? Unreadable : command[index];
        }

        return null;
    }

    private static bool Switches(string token) => token switch
    {
        [] or ['-', ..] => true,
        ['/', ..] => token.LastIndexOf('/') is 0 || token.Contains(':'),
        _ => TargetlessWords.Contains(token, StringComparer.Ordinal),
    };

    private static bool NamesTarget(string token, string? here) =>
        token.AsSpan().ContainsAny(Undecidable) || NamesProject(token) || Directory.Exists(Located(here, token));

    private static bool NamesProject(string token) => SolutionFile.IsSolutionFile(token) || SolutionFile.IsProjectFile(token);
}
