namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const int MaxListed = 5;

    private readonly record struct Unit(string Text, bool Feeds);

    private sealed record Batch(Stage[] Stages, GuardVerdict[] Verdicts, bool[] Replaced, string Text, Placement[] Placed);

    private static List<Unit> Units(Batch batch)
    {
        List<Unit> units = [];

        for (var index = 0; index < batch.Stages.Length; index++)
        {
            if (!batch.Replaced[index])
                continue;

            var last = Ended(batch, index);

            units.Add(new Unit(Plain(batch.Text[batch.Placed[index].Span.Start..batch.Placed[last].Span.End]), Feeding(batch, index, last)));
            Array.Fill(batch.Replaced, true, index, last - index + 1);
            index = last;
        }

        return units;
    }

    private static int Ended(Batch batch, int first)
    {
        var last = first;

        while (last + 1 < batch.Stages.Length && (batch.Stages[last + 1].Fed || Opened(batch, first, last)))
            last++;

        return last;
    }

    private static bool Opened(Batch batch, int first, int last) =>
        last > first && Depth(batch.Text[batch.Placed[first + 1].Span.Start..batch.Placed[last].Span.End]) > 0;

    private static bool Feeding(Batch batch, int first, int last)
    {
        for (var index = first + 1; index <= last; index++)
        {
            if (!batch.Verdicts[index].Denied && !Filters(batch.Stages[index].Text))
                return true;
        }

        return false;
    }

    private static string Plain(string unit)
    {
        var bare = Unkeyworded(unit.Trim().TrimStart('(', '{', ' '));

        return Depth(bare) < 0 ? bare.TrimEnd(')', '}', ' ') : bare;
    }

    private static string Named(Unit unit) => "'" + Abridged(unit.Text) + "'";

    private static string Orphaned(List<Unit> units) =>
        string.Concat(units.FindAll(static unit => unit.Feeds).ConvertAll(static unit =>
            "  |  " + Named(unit) + " is one pipeline, so its later stages are not listed - do their part from the call's answer"));

    private static string Omitting(List<Unit> units, bool gated) =>
        "  |  re-issue the command in Bash without " + string.Join(" and ", units.ConvertAll(Named).Distinct(StringComparer.Ordinal))
        + ", everything else unchanged" + (gated ? ", and keep each && and || condition on it" : string.Empty);
}
