using System.Text.RegularExpressions;

namespace TerseSharp.Core;

internal static partial class ResxFindings
{
    private const int ShownValue = 40;

    public static ResxFinding[] Of(ResxFamily family, ResxEntries[] files)
    {
        if (!files[0].IsRead)
            return [];

        ResxFile[] named = [.. family.Files];
        var keys = new ResxKeys(files[0]);

        return
        [
            .. named.SelectMany((file, at) => Duplicates(file, files[at])),
            .. named.SelectMany((file, at) => Whitespace(file, files[at])),
            .. PathSweep.Parts(family.Cultures.Count, at => Culture(family.Cultures[at], files[at + 1], files[0], keys), CancellationToken.None).SelectMany(static found => found),
            .. ResxDesignerText.Undeclared(family, files[0]).Select(name => Undeclared(family, name)),
            .. named.Where((_, at) => files[at] is { IsRead: true, IsSorted: false }).Select(Unsorted),
        ];
    }

    private static IEnumerable<ResxFinding> Duplicates(ResxFile file, ResxEntries read) => read
        .All
        .GroupBy(static entry => entry.Name, StringComparer.Ordinal)
        .Where(static group => group.Count() > 1)
        .Select(group => new ResxFinding(
            "RESX004",
            file.Relative,
            group.Key,
            "DUPLICATE",
            string.Create(
                CultureInfo.InvariantCulture,
                $"declared at lines {string.Join(", ", group.Select(static entry => entry.Line))} - GenerateResource fails on a duplicate name")));

    private static IEnumerable<ResxFinding> Whitespace(ResxFile file, ResxEntries read) => read
        .Translatable
        .Where(static entry => !entry.Preserved && IsTrimmable(entry.Value))
        .Select(entry => new ResxFinding(
            "RESX007",
            file.Relative,
            entry.Name,
            "WHITESPACE",
            "leading or trailing whitespace without xml:space=\"preserve\" is trimmed at runtime"));

    private static bool IsTrimmable(string value) => value.Length > 0 && value.AsSpan().Trim().Length < value.Length;

    private static List<ResxFinding> Culture(ResxFile file, ResxEntries read, ResxEntries neutral, ResxKeys keys)
    {
        var aligned = keys.Aligned(read);
        List<ResxFinding> found = [];

        foreach (var source in neutral.Translatable)
        {
            if (Translated(file, source, aligned.Entries[keys[source.Name]]) is { } finding)
                found.Add(finding);
        }

        found.AddRange(aligned.Strays
            .Where(stray => !Array.Exists(neutral.All, entry => string.Equals(entry.Name, stray.Name, StringComparison.Ordinal)))
            .Select(stray => new ResxFinding("RESX005", file.Relative, stray.Name, "ORPHAN", "not declared in the neutral file, so it is never loaded")));

        return found;
    }

    private static ResxFinding? Translated(ResxFile file, ResxEntry source, ResxEntry? translated)
    {
        if (translated is null)
            return Missing(file, source);

        if (Compared(source.Value, translated.Value) is { } detail)
            return new("RESX002", file.Relative, source.Name, "PLACEHOLDER", detail);

        return translated.Value.Length is 0
            ? new("RESX006", file.Relative, source.Name, "EMPTY", "the localized value is empty")
            : null;
    }

    private static ResxFinding Missing(ResxFile file, ResxEntry source) => new(
        "RESX001",
        file.Relative,
        source.Name,
        "MISSING",
        string.Create(CultureInfo.InvariantCulture, $"no {file.Culture} value; neutral=\"{Shorten(source.Value)}\""));

    private static ResxFinding Undeclared(ResxFamily family, string name) => new(
        "RESX009",
        family.Designer ?? string.Empty,
        name,
        "DESIGNER",
        "the generated designer does not expose this key - regenerate it before referencing the key from C#");

    private static ResxFinding Unsorted(ResxFile file) =>
        new("RESX008", file.Relative, "-", "UNSORTED", "the keys are not in ordinal order, which makes merges conflict");

    private static string? Compared(string neutral, string translated)
    {
        if (!neutral.Contains('{') && !translated.Contains('{'))
            return null;

        var expected = Indices(neutral);
        var actual = Indices(translated);

        return expected.SequenceEqual(actual) ? null : Compared(expected, actual);
    }

    private static string? Compared(int[] expected, int[] actual)
    {
        var extra = actual.Except(expected).Order().ToArray();
        var absent = expected.Except(actual).Order().ToArray();

        return (extra, absent) switch
        {
            ([], []) => null,
            ([], _) => string.Create(CultureInfo.InvariantCulture, $"neutral has {Braces(expected)}, this culture has {Braces(actual)} - {Braces(absent)} is never filled in"),
            _ => string.Create(CultureInfo.InvariantCulture, $"this culture has {Braces(extra)} which the neutral value does not - string.Format throws FormatException"),
        };
    }

    private static int[] Indices(string value)
    {
        List<int> found = [];

        foreach (var match in Placeholder().EnumerateMatches(value))
        {
            var index = Index(value.AsSpan(match.Index + 1, match.Length - 1));

            if (!found.Contains(index))
                found.Add(index);
        }

        return [.. found];
    }

    private static int Index(ReadOnlySpan<char> placeholder) =>
        int.Parse(placeholder[..placeholder.IndexOfAny(',', ':', '}')], CultureInfo.InvariantCulture);

    private static string Braces(IEnumerable<int> indices) =>
        string.Join(",", indices.Select(index => string.Create(CultureInfo.InvariantCulture, $"{{{index}}}")));

    private static string Shorten(string value)
    {
        var single = value.ReplaceLineEndings(" ");

        return single.Length <= ShownValue ? single : single[..ShownValue] + "...";
    }

    [GeneratedRegex(@"\{(\d+)(?:[,:][^}]*)?\}", RegexOptions.None, 2000)]
    private static partial Regex Placeholder();
}
