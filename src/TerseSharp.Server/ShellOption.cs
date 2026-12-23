namespace TerseSharp.Server;

internal readonly record struct ShellOption(char Key, bool Attached)
{
    public const char Pattern = 'e';
    public const char PatternFile = 'f';
    public const char Filter = 'g';

    private const char Other = '?';
    private const string GrepLetters = "efABCmdD";
    private const string RipgrepLetters = "efgtTABCmMjdrE";
    private const string LineLetters = "ncs";

    private static readonly string[] Cmdlets = ["get-childitem", "gci", "get-content", "gc", "select-string", "sls"];

    private static readonly string[] Switches =
    [
        "-Recurse", "-File", "-Directory", "-Force", "-Name", "-Hidden", "-ReadOnly", "-System", "-FollowSymlink", "-Raw", "-Wait", "-AsByteStream",
        "-SimpleMatch", "-CaseSensitive", "-Quiet", "-List", "-AllMatches", "-NotMatch", "-NoEmphasis", "-Verbose", "-Debug",
    ];

    private static readonly string[] ShortSwitches = ["-r", "-s", "-n", "-h", "-w", "-q", "-a", "-ad", "-af", "-ah", "-ar", "-as"];

    private static readonly string[] Valued =
    [
        "--after-context", "--before-context", "--context", "--max-count", "--exclude", "--exclude-dir", "--exclude-from", "--directories", "--devices",
        "--label", "--binary-files", "--type", "--type-not", "--type-add", "--max-columns", "--threads", "--max-depth", "--replace", "--encoding",
        "--sort", "--sortr", "--ignore-file", "--pre", "--pre-glob", "--max-filesize", "--context-separator", "--colors", "--engine",
        "--lines", "--bytes", "--pid", "--sleep-interval",
    ];

    public int Width => Key is '\0' || Attached ? 1 : 2;

    public static bool IsCmdlet(string program) => Cmdlets.Contains(program, StringComparer.OrdinalIgnoreCase);

    public static bool Knows(string program) => IsCmdlet(program) || Letters(program).Length > 0;

    public static bool Abbreviates(string token, string name) => token.Length > 2 && name.StartsWith(token, StringComparison.OrdinalIgnoreCase);

    public static ShellOption Of(string program, string token) => token switch
    {
        _ when IsCmdlet(program) => new(Parameter(token), false),
        ['-', '-', ..] => Long(token),
        _ => Short(token, Letters(program)),
    };

    private static char Parameter(string token) => token switch
    {
        "-e" => Pattern,
        _ when Abbreviates(token, "-Filter") || Abbreviates(token, "-Include") => Filter,
        _ when ShortSwitches.Contains(token, StringComparer.OrdinalIgnoreCase) || Array.Exists(Switches, name => Abbreviates(token, name)) => '\0',
        _ => Other,
    };

    private static ShellOption Long(string token)
    {
        var equals = token.IndexOf('=', StringComparison.Ordinal);
        var name = equals < 0 ? token : token[..equals];

        return new(
            name switch
            {
                "--regexp" => Pattern,
                "--file" => PatternFile,
                "--glob" or "--iglob" or "--include" => Filter,
                _ when Valued.Contains(name, StringComparer.Ordinal) => Other,
                _ => '\0',
            },
            equals >= 0);
    }

    private static ShellOption Short(string token, string letters)
    {
        var at = token.AsSpan().IndexOfAny(letters);

        return at < 0 ? default : new(token[at] is Pattern or PatternFile or Filter ? token[at] : Other, at < token.Length - 1);
    }

    private static string Letters(string program) => Path.GetFileNameWithoutExtension(program) switch
    {
        "grep" or "egrep" or "fgrep" => GrepLetters,
        "rg" => RipgrepLetters,
        "head" or "tail" => LineLetters,
        _ => string.Empty,
    };
}
