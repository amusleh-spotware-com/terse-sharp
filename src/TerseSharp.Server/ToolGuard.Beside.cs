namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string AsWritten = "TerseSharp guard: this command runs as written. For the read in it, next time call: ";

    private static GuardVerdict Lightened(GuardVerdict verdict) => verdict is { Denied: true, Weight: GuardWeight.Cheap } ? Allowed : verdict;

    private static List<Judgement> Lightened(List<Judgement> judged) => judged.Exists(static entry => entry.Verdict.Works)
        ? judged.ConvertAll(static entry => entry with { Verdict = Lightened(entry.Verdict) })
        : judged;

    private static GuardVerdict[] Marked(Stage[] stages, bool[] bodies, GuardVerdict[] verdicts)
    {
        GuardVerdict[] marked = [.. verdicts.Index().Select(entry => entry.Item.Denied || bodies[entry.Index] ? entry.Item : entry.Item with { Works = IsWork(stages, entry.Index) })];

        return Array.Exists(marked, static verdict => verdict.Works) ? Array.ConvertAll(marked, Lightened) : marked;
    }

    private static GuardVerdict Combined(Stage[] stages, GuardVerdict[] verdicts)
    {
        var works = verdicts.Index().Any(entry => !entry.Item.Denied && IsWork(stages, entry.Index));
        var refused = Array.Find(verdicts, static verdict => verdict.Denied);

        return (refused is null ? Allowed : refused with { Weight = Firmest(verdicts) }) with { Works = works };
    }

    private static GuardWeight Firmest(IEnumerable<GuardVerdict> verdicts) =>
        verdicts.Where(static verdict => verdict.Denied).Select(static verdict => verdict.Weight).DefaultIfEmpty(GuardWeight.Firm).Min();

    private static GuardVerdict? Tolerated(Stage[] stages, GuardVerdict[] verdicts) =>
        Firmest(verdicts) is not GuardWeight.Firm && StandsBeside(stages, verdicts) ? Advising(Array.FindAll(verdicts, static verdict => verdict.Denied)) : null;

    private static bool StandsBeside(Stage[] stages, GuardVerdict[] verdicts)
    {
        var (works, denied) = (false, false);

        for (var index = 0; index < stages.Length; index++)
        {
            if (!stages[index].Fed && works && !denied)
                return true;

            works = verdicts[index].Works || (stages[index].Fed && works);
            denied = verdicts[index].Denied || (stages[index].Fed && denied);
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
