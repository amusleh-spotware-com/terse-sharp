namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static List<string> Named(string[] command)
    {
        List<string> named = [with(command.Length)];
        var patterns = LeadsWithPattern(command) ? 1 : 0;

        foreach (var index in Plain(command))
        {
            if (patterns-- > 0)
                continue;

            foreach (var operand in Listing(command[0], command[index]))
                BraceExpansion.Into(Bare(operand), named);
        }

        return Filters(command) is [var filter] && !filter.Contains('/') && !filter.StartsWith('!') ? Filtered(named, filter) : named;
    }

    private static bool LeadsWithPattern(string[] command) =>
        Patterned(command) && !ScriptFlagged(command) && !ListsFiles(command) && !Optioned(command, ShellOption.Pattern).Any();

    private static bool ListsFiles(string[] command) => Driver(command[0]) is "rg" && command.Contains("--files", StringComparer.Ordinal);

    private static string[] Listing(string program, string word) =>
        ShellOption.IsCmdlet(program) ? word.Split(',', StringSplitOptions.RemoveEmptyEntries) : [word];

    private static List<string> Filtered(List<string> named, string filter) =>
        named is [] ? ["**/" + filter] : named.ConvertAll(operand => IsFolder(operand) ? Below(operand) + "**/" + filter : operand);

    private static bool IsFolder(string operand) => operand is "." or [.., '/'] || !Path.GetFileName(operand.AsSpan()).ContainsAny('.', '*');

    private static string[] Filters(string[] command) =>
        [.. Optioned(command, ShellOption.Filter).Where(at => at < command.Length).SelectMany(at => Listing(command[0], command[at]))];

    private static IEnumerable<int> Plain(string[] command)
    {
        for (var index = 1; index < command.Length; index++)
        {
            var width = Flag(command, index);

            if (width is 0)
                yield return index;
            else
                index += width - 1;
        }
    }

    private static IEnumerable<int> Optioned(string[] command, char key)
    {
        for (var index = 1; index < command.Length; index++)
        {
            if (command[index] is ['-', _, ..] && ShellOption.Of(command[0], command[index]) is { Attached: false } option && option.Key == key)
                yield return index + 1;

            index += Math.Max(0, Flag(command, index) - 1);
        }
    }

    private static int Flag(string[] command, int index)
    {
        var token = command[index];
        var redirect = RedirectOperatorLength(token);
        var known = ShellOption.Knows(command[0]);

        return token switch
        {
            _ when redirect > 0 => token.Length > redirect ? 1 : 2,
            ['-', _, ..] when known => ShellOption.Of(command[0], token).Width,
            _ when Patterned(command) && IsSeparatedScriptFlag(token) => 2,
            ['-', ..] => 1,
            _ when !known && IsCount(token) && command[index - 1].StartsWith('-') => 1,
            _ => 0,
        };
    }

    private static bool TakesValue(string program, string flag) => ShellOption.IsCmdlet(program) && ShellOption.Of(program, flag).Width is 2;

    private static bool IsFind(string[] command) => command is [var driver, ..] && Driver(driver) is "find";

    private static List<string> Found(string[] command)
    {
        var flags = Array.FindIndex(command, 1, static token => token.StartsWith('-'));
        var directories = flags < 0 ? command[1..] : command[1..flags];
        var named = Array.FindIndex(command, static token => token is "-name" or "-iname") + 1;
        var pattern = "**/" + (named > 0 && named < command.Length ? command[named] : "*");

        return directories is [] ? [pattern] : [.. directories.Select(directory => Below(directory) + pattern)];
    }

    private static string Below(string directory) => directory is "." or "./" ? string.Empty : directory.TrimEnd('/') + "/";
}
