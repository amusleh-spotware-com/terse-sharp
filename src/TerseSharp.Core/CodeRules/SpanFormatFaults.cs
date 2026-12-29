using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class SpanFormatFaults
{
    public static RuleHit? Find(string format)
    {
        var runs = DateFormat.Runs(format);
        ImmutableArray<FormatRun> escaped = [.. runs.Select(Escaped)];

        return runs.Except(escaped).FirstOrDefault() is { Text: not null } bare
            ? new($"has a bare '{bare.Text}' in a TimeSpan format, which throws", DateFormat.Quoted(DateFormat.Rewritten(format, escaped)))
            : null;
    }

    private static FormatRun Escaped(FormatRun run) => run.Letter switch
    {
        'd' or 'h' or 'm' or 's' or 'f' or 'F' => run,
        'H' or 'M' => run.Lowered,
        _ => run with { Text = string.Concat(run.Text.Select(static letter => "\\" + letter)) },
    };
}
