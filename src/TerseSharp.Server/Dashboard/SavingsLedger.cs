using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerseSharp.Server.Dashboard;

internal static partial class SavingsLedger
{
    private const string AnotherVersion = "ref";
    private const string CodeBehind = ".cs";
    private const string NeutralCulture = "neutral";

    private static readonly FrozenSet<string> Shelled =
        FrozenSet.ToFrozenSet(["build", "run_tests", "rerun_failed", "list_tests"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByArgument =
        FrozenSet.ToFrozenSet(["get_file_outline", "read_text", "xaml_outline", "xaml_codebehind", "razor_outline", "razor_codebehind", "resx_get"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByAnswer =
        FrozenSet.ToFrozenSet(["get_symbol", "get_symbol_source"], StringComparer.Ordinal);

    private static readonly string[] Partial = ["startLine", "endLine", "lines", "ranges", "tail", "section", "select", "columns", "headings"];

    public static bool Measures(string tool) => Shelled.Contains(tool) || ReadsFiles(tool);

    public static bool ReadsFiles(string tool) => ByArgument.Contains(tool) || ByAnswer.Contains(tool);

    public static TextSize? Printed(string tool, TextSize? shown) => Shelled.Contains(tool) ? shown : null;

    public static async Task<FileReads> ReadAsync(string tool, IDictionary<string, JsonElement> arguments, string answer, string root, CancellationToken cancellationToken)
    {
        Named[] files = [.. Paths(tool, arguments, answer).Select(path => new Named(path, Existing(path, root))).Where(static named => named.File is not null).DistinctBy(static named => named.File?.FullName, PathBoundary.Comparer)];

        if (files is [] || Passed(arguments, AnotherVersion))
            return FileReads.None;

        var partial = Array.Exists(Partial, name => Passed(arguments, name));
        var parts = AnswerParts.Read(answer, [.. files.Select(static named => named.Path)]);
        var seen = await Task.WhenAll(files.Zip(parts, (named, part) => SeenAsync(named.File, part, partial, cancellationToken))).ConfigureAwait(false);

        return Array.Exists(seen, static file => file is null) ? FileReads.None : new([.. seen.OfType<SeenFile>()], partial);
    }

    private static async Task<SeenFile?> SeenAsync(FileInfo? file, AnswerPart part, bool partial, CancellationToken cancellationToken)
    {
        var isPart = partial || part.Clipped;

        if (file is null || await BuiltInRead.SeenAsync(file, isPart, cancellationToken).ConfigureAwait(false) is not { } seen)
            return null;

        return isPart ? seen with { ReturnedCharacters = part.Returned.Characters, ReturnedTokens = part.Returned.Tokens, Clipped = part.Clipped } : seen;
    }

    internal static IEnumerable<string> Paths(string tool, IDictionary<string, JsonElement> arguments, string answer) => tool switch
    {
        "xaml_codebehind" or "razor_codebehind" => Texts(arguments, "path").SelectMany(static path => (string[])[path, path + CodeBehind]),
        "resx_get" => Texts(arguments, "path").SelectMany(path => Translations(path, answer)),
        _ when ByArgument.Contains(tool) => Answered([.. Texts(arguments, "path"), .. Texts(arguments, "paths")], answer),
        _ when ByAnswer.Contains(tool) => Declaring().Matches(answer).Select(static match => match.Groups["path"].Value),
        _ => [],
    };

    private static IEnumerable<string> Translations(string path, string answer)
    {
        var cultures = Cultures().Match(answer).Groups["list"].Value;
        var extension = Path.GetExtension(path);
        var stem = path[..^extension.Length];
        var culture = Path.GetExtension(stem);
        var family = culture is ['.', .. var name] && ResxCulture.IsCulture(name) ? stem[..^culture.Length] : stem;

        return cultures.Length is 0
            ? [path]
            : cultures.Split(',').Select(token => token is NeutralCulture ? family + extension : $"{family}.{token}{extension}");
    }

    private static IEnumerable<string> Answered(string[] requested, string answer) =>
        requested is [_, _, ..] ? requested.Where(path => HeadsAnEntry(path, answer)) : requested;

    private static bool HeadsAnEntry(string path, ReadOnlySpan<char> answer)
    {
        foreach (var line in answer.EnumerateLines())
        {
            if (line.SequenceEqual(path))
                return true;
        }

        return false;
    }

    private static bool Passed(IDictionary<string, JsonElement> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.ValueKind switch
        {
            JsonValueKind.False or JsonValueKind.Null => false,
            JsonValueKind.Number => value.GetDouble() is not 0,
            JsonValueKind.String => !value.ValueEquals(string.Empty),
            _ => true,
        };

    private static IEnumerable<string> Texts(IDictionary<string, JsonElement> arguments, string name) => arguments.TryGetValue(name, out var value)
        ? Texts(value)
        : [];

    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString() ?? string.Empty],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        _ => [],
    };

    private static FileInfo? Existing(string path, string root)
    {
        try
        {
            return path.Length > 0 && new FileInfo(Path.GetFullPath(path, root)) is { Exists: true } file ? file : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    private readonly record struct Named(string Path, FileInfo? File);

    [GeneratedRegex(@"^(?:at )?(?<path>(?:[A-Za-z]:)?[^:\r\n]+\.(?:cs|razor|cshtml|xaml|axaml)):\d", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Declaring();

    [GeneratedRegex(@"^cultures=(?<list>[^\s]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Cultures();
}
