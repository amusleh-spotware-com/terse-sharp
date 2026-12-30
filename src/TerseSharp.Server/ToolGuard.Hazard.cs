namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] Concealing =
    [
        "bash", "sh", "zsh", "dash", "ksh", "eval", "exec", "env", "command", "builtin", "xargs", "parallel", "script", "flock", "trap", "sudo",
        "time", "nohup", "nice", "ionice", "timeout", "stdbuf", "setsid", "watch", "pwsh", "powershell", "cmd",
        "winpty", "coproc", "start", "doas", "unbuffer", "strace", "case", "iex", "invoke-expression", "start-process", "start-job", "foreach-object", "foreach", "%",
    ];

    private static readonly string[] Builders = ["dotnet", "msbuild"];
    private static readonly string[] Concealed = [.. Builders, "sed", "perl"];

    private static bool IsHazard(Stage stage, string? cwd, int depth)
    {
        var text = Statement(stage.Text);

        if (InsideWeight(stage.Text, cwd) is GuardWeight.Firm)
            return true;

        if (Unwrapped(text) is { } inside)
            return depth >= MaxNesting || Array.Exists(Stages(Sheltered(inside.Text)), inner => IsHazard(inner, cwd, depth + 1));

        var wrapped = depth > 0 || stage.Text.Contains(FunctionBody, StringComparison.Ordinal);

        if (wrapped && Builds(text))
            return true;

        return Conceals(stage, text) || StoresSource(text, cwd);
    }

    private static bool Builds(string text) =>
        Command(text) is [var driver, ..] && Builders.Contains(Driver(driver), StringComparer.OrdinalIgnoreCase) && Replaced(text, null) is not null;

    private static bool Conceals(Stage stage, string text)
    {
        if (Command(text) is not [var program, .. var arguments])
            return false;

        var driver = Driver(program);

        if (stage.Fed && ScriptShells.Contains(driver, StringComparer.OrdinalIgnoreCase) && Array.TrueForAll(arguments, static token => token.StartsWith('-')))
            return true;

        return (FirstWord(text) is [.., ')'] || Concealing.Contains(driver, StringComparer.OrdinalIgnoreCase)) && Array.Exists(Concealed, name => Mentions(text, name));
    }

    private static bool StoresSource(string text, string? cwd) =>
        Files(text).Exists(redirect => IsSourceName(redirect.Target) && Strays(redirect.Target, cwd))
        || Targets(Command(text)).Any(target => Strays(target, cwd));

    private static IEnumerable<string> Targets(string[] command)
    {
        if (command is not [var program, .. var arguments])
            return [];

        return Driver(program).ToUpperInvariant() switch
        {
            "CP" or "MV" or "INSTALL" or "RSYNC" or "LN" => BeforeRedirects(arguments).TakeLast(1),
            "DD" => arguments.Where(static token => token.StartsWith("of=", StringComparison.Ordinal)).Select(static token => token[3..]),
            "SED" when Rewrites("sed", command) => Edited(arguments),
            "PERL" when Array.Exists(command, PerlInPlace) => Edited(arguments),
            "SORT" => Sorted(arguments),
            "SPONGE" => BeforeRedirects(arguments).Where(static token => !token.StartsWith('-')),
            _ => WriterOperands(command),
        };
    }

    private static IEnumerable<string> Sorted(string[] arguments) => arguments.Index()
        .Select(entry => SortedInto(entry.Item, entry.Index + 1 < arguments.Length ? arguments[entry.Index + 1] : string.Empty))
        .OfType<string>();

    private static string? SortedInto(string option, string next)
    {
        if (option.StartsWith("--o", StringComparison.Ordinal))
            return option.IndexOf('=') is > 0 and var equals ? option[(equals + 1)..] : next;

        if (option is not ['-', not '-', ..] || option.AsSpan().IndexOfAny("oktST") is not (> 0 and var at) || option[at] is not 'o')
            return null;

        return at + 1 < option.Length ? option[(at + 1)..] : next;
    }

    private static IEnumerable<string> Edited(string[] arguments)
    {
        var scripted = Array.Exists(arguments, TakesScript);
        var operands = BeforeRedirects(arguments).Index().Where(entry => !entry.Item.StartsWith('-') && !(entry.Index > 0 && TakesScript(arguments[entry.Index - 1])));

        return operands.Select(static entry => entry.Item).Skip(scripted ? 0 : 1).DefaultIfEmpty(string.Empty);
    }

    private static bool TakesScript(string token) => token is "--expression" or ['-', not '-', .., 'e'] or "-e";
}
