using System.Collections.Immutable;
using System.Text.RegularExpressions;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static partial class PolicyLines
{
    private const string Overridden = "WARNING policy overridden  ";
    private const string Warned = "WARNING policy  ";
    private const string Refused = "ERROR PolicyViolation: ";
    private const string RefusedPart = "REFUSED ";
    private const string ByPolicy = ": PolicyViolation - ";
    private const string Advice = "; remedy: ";
    private const string Protected = "nothing was written: ";
    private const string MoreUnder = " more under ";
    private const string NotNamed = "not named";

    public static ImmutableArray<RuleFinding> Read(string answer)
    {
        var rejected = answer.AsSpan().TrimStart().StartsWith(Refused, StringComparison.Ordinal);
        var findings = ImmutableArray.CreateBuilder<RuleFinding>();

        foreach (var line in answer.AsSpan().EnumerateLines())
        {
            rejected = line.StartsWith(RefusedPart, StringComparison.Ordinal) ? line.Contains(ByPolicy, StringComparison.Ordinal) : rejected;

            if (Judged(line, rejected) is { } finding)
                findings.Add(finding);
        }

        return findings.ToImmutable();
    }

    private static RuleFinding? Judged(ReadOnlySpan<char> line, bool rejected) => line switch
    {
        _ when line.StartsWith(Overridden, StringComparison.Ordinal) => Named(line[Overridden.Length..], FindingVerdict.Overridden),
        _ when line.StartsWith(Warned, StringComparison.Ordinal) => Named(line[Warned.Length..], FindingVerdict.Warned),
        _ when rejected => Finding(Bare(line), FindingVerdict.Rejected),
        _ => null,
    };

    private static ReadOnlySpan<char> Bare(ReadOnlySpan<char> line)
    {
        var told = line.IndexOf(Advice, StringComparison.Ordinal) is var end and >= 0 ? line[..end] : line;

        return told.IndexOf(Protected, StringComparison.Ordinal) is var at and >= 0 ? told[(at + Protected.Length)..] : told;
    }

    private static RuleFinding? Named(ReadOnlySpan<char> text, FindingVerdict verdict) => Finding(text, verdict) ?? Unlisted(text, verdict);

    private static RuleFinding? Unlisted(ReadOnlySpan<char> text, FindingVerdict verdict) => text.IndexOf(MoreUnder, StringComparison.Ordinal) is > 0 and var end && int.TryParse(text[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
        ? new(NotNamed, verdict, count, string.Empty, text.ToString())
        : null;

    private static RuleFinding? Finding(ReadOnlySpan<char> text, FindingVerdict verdict)
    {
        if (!Shape().IsMatch(text))
            return null;

        var groups = Shape().Match(text.ToString()).Groups;

        return new(
            groups["id"].Value,
            verdict,
            int.TryParse(groups["count"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 1,
            groups["place"].Value,
            groups["text"].Value);
    }

    [GeneratedRegex(@"^(?<id>[A-Za-z]{2,12}\d{2,6})  (?<place>\S.*?)(?:  x(?<count>\d{1,6}))?  (?<text>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}
