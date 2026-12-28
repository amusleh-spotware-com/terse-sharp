using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TerseSharp.Server.Reports;

internal sealed partial record IssueDraft(string Title, string Body)
{
    private const int MaxTitle = 160;
    private const int MaxText = 20_000;
    private const string MarkerName = "terse-report-";

    private static readonly string[] Sections = ["### Reproduction", "### Actual", "### Expected"];

    public string Marker => MarkerName + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Title.ToUpperInvariant())).AsSpan(0, 8));

    public string? Tool => Mentioned(Title) ?? Mentioned(Body);

    public string Published => string.Create(CultureInfo.InvariantCulture, $"{Body}\n\n---\n{UsageReport.Product}, sent with `terse report submit`. Ref {Marker}\n");

    public static IssueDraft Parse(string text)
    {
        var trimmed = text.ReplaceLineEndings("\n").AsSpan().Trim();
        var end = trimmed.IndexOf('\n');
        var heading = end < 0 ? trimmed : trimmed[..end];

        return heading.StartsWith("# ", StringComparison.Ordinal)
            ? new(heading[2..].Trim().ToString(), end < 0 ? string.Empty : trimmed[end..].Trim().ToString())
            : new(string.Empty, trimmed.ToString());
    }

    public IReadOnlyList<string> Problems()
    {
        var text = Title + "\n" + Body;

        if (text.Length > MaxText)
            return [string.Create(CultureInfo.InvariantCulture, $"the text is over {MaxText} characters")];

        return
        [
            .. ((string?[])
            [
                Title.Length is 0 or > MaxTitle ? string.Create(CultureInfo.InvariantCulture, $"the first line must be '# <title>' of 1 to {MaxTitle} characters") : null,
                Tool is null ? "it names no TerseSharp tool" : null,
                Visible(text).Length < text.Length ? "it holds a control or invisible character, which can hide text in a terminal" : null,
                Found(UserFolder(), text, "it holds a path inside a user folder"),
                Found(Secret(), text, "it holds something shaped like a password, key or token"),
                Found(Email(), text, "it holds an email address"),
            ]).OfType<string>(),
            .. Sections.Where(section => !Body.Contains(section, StringComparison.Ordinal)).Select(section => "missing section " + section),
        ];
    }

    public static string Visible(string text) => string.Concat(text.EnumerateRunes().Where(rune => !IsHidden(rune)));

    private static bool IsHidden(Rune rune) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.Control => rune.Value is not ('\n' or '\t'),
        UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => true,
        _ => false,
    };

    private static string? Found(Regex pattern, string text, string problem) =>
        pattern.Match(text) is { Success: true } match ? problem + ": " + Visible(match.Value) : null;

    public IReadOnlyList<string> Named(IEnumerable<string> privateNames)
    {
        var text = Title + "\n" + Body;

        return [.. privateNames.Where(name => name.Length >= 3 && IsNamed(text, name)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static bool IsNamed(string text, string name) =>
        Regex.IsMatch(text, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string? Mentioned(string text)
    {
        foreach (var word in Word().EnumerateMatches(text))
        {
            if (ToolGroups.Named(text[word.Index..(word.Index + word.Length)]) is { } tool)
                return tool;
        }

        return null;
    }

    [GeneratedRegex("[A-Za-z_]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"(?i:\b[A-Z]:[\\/]+(?:users|home)[\\/]+[^\\/\s]+)|(?i:(?<![\w.\-\\/])\\{2,}[^\s\\/""'`]+[\\/]+(?:[^\s\\/""'`]+[\\/]+)?(?:users|home)[\\/]+[^\\/\s]+)|(?i:(?<![\w.\-\\/])/(?:mnt/)?[A-Z]/users/+[^/\s]+)|(?<![\w.\-\\/]|https?:)/+(?:(?:var|usr|export|private)/|Volumes/[^/\s]+/)?(?:Users|home)/+[^/\s]+|(?:\b[A-Za-z]-|(?<=[\\/]))-(?:Users|home)-\w+", RegexOptions.CultureInvariant)]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"\b(?:gh[opsur]_|github_pat_|glpat-|sk-|xox[abprs]-|AKIA|AIza)[A-Za-z0-9_\-]{10,}|\beyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{5,}|-----BEGIN [A-Z ]*PRIVATE KEY|\bBearer\s+[A-Za-z0-9._\-]{16,}|(?:password|passwd|pwd|secret|(?:api|account|access|private)[_-]?key|(?:access|auth|refresh)[_-]?token)[""']?\s*[=:]\s*[""']?[^\s""']{6,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Secret();

    [GeneratedRegex(@"\b[A-Z0-9._%+\-]+@(?!example\.)[A-Z0-9\-]+(?:\.[A-Z0-9\-]+)*\.[A-Z]{2,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Email();
}
