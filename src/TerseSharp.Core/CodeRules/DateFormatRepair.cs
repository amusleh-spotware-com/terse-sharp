using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormatRepair
{
    private const string Specifiers = "yMdHhmsfFtzKYD";

    private const char None = '\0';

    public static ImmutableArray<FormatRun> Read(string format) => [.. DateFormat.Runs(format).Where(static run => Specifiers.Contains(run.Letter, StringComparison.Ordinal))];

    public static ImmutableArray<FormatRun> Repaired(string format, ImmutableArray<FormatRun> runs) =>
        [.. Enumerable.Range(0, runs.Length).Select(at => Repair(format, runs, at))];

    public static string Corrected(string format) => DateFormat.Rewritten(format, Repaired(format, Read(format)));

    private static FormatRun Repair(string format, ImmutableArray<FormatRun> runs, int at)
    {
        var run = runs[at];

        return run.Letter switch
        {
            'Y' or 'D' when run.Length > 1 => run.Lowered,
            'm' when IsInDate(runs, at) => run.Raised,
            'M' when FollowsHour(format, runs, at) => run.Lowered,
            'h' when runs.Length > 1 && !Has(runs, 't') => run.Raised,
            _ => run,
        };
    }

    private static bool IsInDate(ImmutableArray<FormatRun> runs, int at) =>
        IsDatePart(LetterAt(runs, at - 1)) && IsDatePart(LetterAt(runs, at + 1)) && LacksItsMonth(runs);

    private static bool IsDatePart(char letter) => letter is 'y' or 'Y' or 'd' or 'D' or None;

    private static bool LacksItsMonth(ImmutableArray<FormatRun> runs) => (Has(runs, 'y') || Has(runs, 'Y')) && !Has(runs, 'M');

    private static bool FollowsHour(string format, ImmutableArray<FormatRun> runs, int at) =>
        LetterAt(runs, at - 1) is 'H' or 'h'
        && (LetterAt(runs, at + 1) is 's' || format.AsSpan(runs[at - 1].End, runs[at].Start - runs[at - 1].End).Contains(':'));

    private static bool Has(ImmutableArray<FormatRun> runs, char letter) => runs.Any(run => run.Letter == letter);

    private static char LetterAt(ImmutableArray<FormatRun> runs, int at) => at >= 0 && at < runs.Length ? runs[at].Letter : None;
}
