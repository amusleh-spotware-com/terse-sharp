using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormatFaults
{
    public static RuleHit? Find(string format, ITypeSymbol type) => type.Name switch
    {
        nameof(TimeSpan) => SpanFormatFaults.Find(format),
        nameof(DateOnly) => Foreign(format, "hHmsfFtzK:", nameof(DateOnly), "time") ?? Misread(format),
        nameof(TimeOnly) => Foreign(format, "dMyz/", nameof(TimeOnly), "date") ?? Misread(format),
        _ => Misread(format),
    };

    private static RuleHit? Foreign(string format, string letters, string type, string part) =>
        DateFormat.Runs(DateFormatRepair.Corrected(format)).FirstOrDefault(run => letters.Contains(run.Letter, StringComparison.Ordinal)) is { Text: { } text }
            ? new($"puts {text} in a {type} format, which throws", $"drop the {part} letters, or format a DateTime")
            : null;

    private static RuleHit? Misread(string format)
    {
        var runs = DateFormatRepair.Read(format);
        var repaired = DateFormatRepair.Repaired(format, runs);

        return runs.Except(repaired).FirstOrDefault() is { Text: not null } wrong
            ? new(Reason(wrong), DateFormat.Quoted(DateFormat.Rewritten(format, repaired)))
            : null;
    }

    private static string Reason(FormatRun run) => run.Letter switch
    {
        'm' => $"reads {run.Text} in a date as minutes",
        'M' => $"reads {run.Text} after the hour as the month",
        'h' => $"reads {run.Text} as a 12-hour clock without tt, so 15:04 loses its afternoon",
        _ => $"prints {run.Text} as plain letters, because the specifier is {run.Lowered.Text}",
    };
}
