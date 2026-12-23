namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string UnknownPath = "<path>";

    internal static readonly string QuoteInCall = "\\" + EscapedDoubleQuote;

    private static string BashRouting(string segment, GuardSite site)
    {
        var command = Command(segment);

        return TextKind(segment) switch
        {
            _ when ListsFiles(command) => Listed(command, site),
            "Grep" when SearchesAPattern(segment) => Searching(segment, command, site),
            "Size" => Listed(command, site) + " stamps=true",
            _ when Outlined(command, segment) is { } source => Call(OutlineTool(source), "path", site.Read(source)),
            "Glob" => Listed(command, site),
            "Edit" => Call("edit_text", "path", site.Read(First(segment))),
            _ => "read_text" + Several("path", "paths", Named(command).ConvertAll(site.Read), UnknownPath),
        };
    }

    private static string? Outlined(string[] command, string segment) =>
        CoveredOperand(segment) is { } covered && !covered.Contains('*') && !IsFind(command) ? covered : null;

    private static string First(string segment) => PathOperands(segment) is [var first, ..] ? Bare(first) : UnknownPath;

    private static string Listed(string[] command, GuardSite site) =>
        "find_files" + site.Root + Several("glob", "globs", (IsFind(command) ? Found(command) : Named(command)).ConvertAll(site.Glob), "*");

    private static string Several(string single, string plural, List<string> values, string fallback) => values switch
    {
        [] => " " + single + "=\"" + fallback + "\"",
        [var only] => " " + single + "=\"" + Trim(only) + "\"",
        _ => " " + plural + "=[" + string.Join(',', values.Select(static value => "\"" + Trim(value) + "\"")) + "]",
    };

    private static string Searching(string segment, string[] command, GuardSite site)
    {
        var operands = Named(command).ConvertAll(site.Glob);
        var sought = SoughtPattern.All(Patterns(segment, command), Flags(command));

        return CoveredOperand(segment) is { } covered && SearchTool(covered) is var markup and not "search_text"
            ? markup + sought.Argument
            : sought.Tool + site.Root + sought.Argument + (operands is [] ? string.Empty : Several("glob", "paths", operands, UnknownPath));
    }

    private static SearchFlags Flags(string[] command)
    {
        var cmdlet = ShellOption.IsCmdlet(command[0]);
        var driver = Driver(command[0]);
        var literal = driver is "fgrep" || Flagged(command, 'F', "--fixed-strings", "-SimpleMatch");

        return new(
            !literal && driver is "grep" && !Flagged(command, 'E', "--extended-regexp") && !Flagged(command, 'P', "--perl-regexp"),
            literal,
            cmdlet ? !Flagged(command, '\0', "-CaseSensitive") : Flagged(command, 'i', "--ignore-case") || (driver is "rg" && Flagged(command, 'S', "--smart-case")),
            Flagged(command, 'v', "--invert-match", "-NotMatch", "--files-without-match") || (driver is not "rg" && Flagged(command, 'L')),
            !cmdlet && Flagged(command, 'w', "--word-regexp"));
    }

    private static bool Flagged(string[] command, char letter, params ReadOnlySpan<string> names)
    {
        var cmdlet = ShellOption.IsCmdlet(command[0]);

        foreach (var token in command)
        {
            foreach (var name in names)
            {
                if (cmdlet ? ShellOption.Abbreviates(token, name) : token.Equals(name, StringComparison.Ordinal))
                    return true;
            }

            if (!cmdlet && ShortFlags(token, letter))
                return true;
        }

        return false;
    }

    private static string?[] Patterns(string segment, string[] command)
    {
        if (!ShellOption.Knows(command[0]) || Array.Exists(command, token => Withholds(command[0], token)))
            return [null];

        var words = Words(Substituted(segment));
        int[] flagged = [.. Optioned(command, ShellOption.Pattern)];

        return [.. (flagged is [] ? Plain(command).Take(1) : flagged).SelectMany(at => Written(words, command, at)).DefaultIfEmpty()];
    }

    private static bool Withholds(string program, string token) =>
        token is ['-', _, ..] && ShellOption.Of(program, token) is { Key: ShellOption.PatternFile } or { Key: ShellOption.Pattern, Attached: true };

    private static string?[] Written(string[] words, string[] command, int at) => at < command.Length && words.Length >= command.Length
        ? Array.ConvertAll(Alternatives(command[0], words[words.Length - command.Length + at]), SoughtPattern.Unquoted)
        : [null];

    private static string[] Alternatives(string program, string word) => word is ['"' or '\'', ..] ? [word] : Listing(program, word);
}
