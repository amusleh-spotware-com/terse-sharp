using System.Text.RegularExpressions;

namespace TerseSharp.Server.Dashboard;

internal static partial class RefusedParts
{
    public static int Count(string answer, IReadOnlyList<string> targets) =>
        Read(answer).Sum(part => Math.Max(1, targets.Count(target => part.Target.Length > 0 && PathBoundary.Comparer.Equals(target, part.Target))));

    public static string? Prevented(string answer) => Read(answer).Select(static part => part.Code).FirstOrDefault(UsageFigures.Prevents);

    private static IEnumerable<Part> Read(string answer) =>
        Refusal().Matches(answer).Select(static match => new Part(match.Groups["target"].Value, match.Groups["code"].Value)).Where(static part => Enum.TryParse<TerseErrorCode>(part.Code, out _));

    private readonly record struct Part(string Target, string Code);

    [GeneratedRegex(@"^(?:REFUSED (?:files\[\d+\] )?(?<target>[^\r\n]*?): (?<code>[A-Z][A-Za-z]+) - |FAILED edit \d+  (?<code>[A-Z][A-Za-z]+): |ERROR (?<code>[A-Z][A-Za-z]+): )", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Refusal();
}
