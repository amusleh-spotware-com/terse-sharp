namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static GuardVerdict? Tolerated(Stage[] stages, Outcome outcome) =>
        Firmest(outcome.Verdicts) is not GuardWeight.Firm && StandsBeside(stages, outcome)
            ? Advising(Array.FindAll(outcome.Verdicts, static verdict => verdict.Denied))
            : null;

    private static bool StandsBeside(Stage[] stages, Outcome outcome)
    {
        var (works, denied) = (false, false);

        for (var index = 0; index < stages.Length; index++)
        {
            if (!stages[index].Fed && works && !denied)
                return true;

            works = outcome.Works[index] || (stages[index].Fed && works);
            denied = outcome.Verdicts[index].Denied || (stages[index].Fed && denied);
        }

        return works && !denied;
    }

    private static GuardVerdict Advising(GuardVerdict[] refused)
    {
        var calls = Distinctly("  then  ", refused.Select(static verdict => verdict.Routing));

        return calls.Length is 0
            ? Allowed
            : Allowed with { Reason = AsWritten + calls, Replaces = Distinctly("; ", refused.Select(static verdict => verdict.Replaces)), Advised = true };
    }

    private static string Distinctly(string separator, IEnumerable<string?> texts) =>
        string.Join(separator, texts.Where(static text => text is { Length: > 0 }).Distinct(StringComparer.Ordinal));
}
