using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const int MaxListed = 5;

    private readonly record struct Unit(string Text, string Fate);

    private readonly record struct Reach(int First, int Last);

    private sealed record Batch(Stage[] Stages, GuardVerdict[] Verdicts, bool[] Replaced, string Text, Placement[] Placed)
    {
        public string Between(int first, int last) => Text[Placed[first].Span.Start..Placed[last].Span.End].Trim();
    }

    private static List<Unit> Units(Batch batch)
    {
        List<Unit> units = [];

        for (var index = 0; index < batch.Stages.Length; index++)
        {
            if (!batch.Replaced[index])
                continue;

            var block = Enclosing(batch, index);
            var reach = block ?? new Reach(index, Ended(batch, index));

            units.Add(block is null ? Alone(batch, reach) : new Unit(batch.Between(reach.First, reach.Last), " passes the replaced output on, so none of it is listed - redo it from the call's answer"));
            Array.Fill(batch.Replaced, true, reach.First, reach.Last - reach.First + 1);
            index = reach.Last;
        }

        return units;
    }

    private static Unit Alone(Batch batch, Reach reach) => new(
        Plain(batch.Between(reach.First, reach.Last)),
        Feeding(batch, reach) ? " is one pipeline, so its later stages are not listed - do their part from the call's answer" : string.Empty);

    private static Reach? Enclosing(Batch batch, int index)
    {
        for (var first = 0; first <= index; first++)
        {
            var last = Closing(batch, first);

            if (last >= index && Onward(batch, last))
                return new Reach(first, Ended(batch, last));
        }

        return null;
    }

    private static int Closing(Batch batch, int first)
    {
        var depth = Depth(batch.Between(first, first));
        var last = first;

        while (depth > 0 && ++last < batch.Stages.Length)
            depth += Depth(batch.Between(last, last));

        return depth is 0 && last > first ? last : -1;
    }

    private static bool Onward(Batch batch, int last)
    {
        var closer = batch.Between(last, last).AsSpan();

        return StoredOutput().IsMatch(closer[(closer.LastIndexOfAny(')', '}') + 1)..])
            || (last + 1 < batch.Stages.Length && batch.Stages[last + 1].Fed);
    }

    [GeneratedRegex(@"(?<![\d>])[1&]?>(?!&\d|[>|]?\s*/dev/null)")]
    private static partial Regex StoredOutput();

    private static int Ended(Batch batch, int first)
    {
        var last = first;

        while (last + 1 < batch.Stages.Length && (batch.Stages[last + 1].Fed || Opened(batch, first, last)))
            last++;

        return last;
    }

    private static bool Opened(Batch batch, int first, int last) =>
        last > first && Depth(batch.Between(first + 1, last)) > 0;

    private static bool Feeding(Batch batch, Reach reach)
    {
        for (var index = reach.First + 1; index <= reach.Last; index++)
        {
            if (!batch.Verdicts[index].Denied && !Filters(batch.Stages[index].Text))
                return true;
        }

        return false;
    }

    private static string Plain(string unit) => Depth(unit) switch
    {
        > 0 => Unkeyworded(unit.TrimStart('(', '{', ' ')),
        < 0 => Unkeyworded(unit.TrimEnd(')', '}', ' ')),
        _ => Unkeyworded(unit),
    };

    private static string Named(Unit unit) => "'" + Abridged(unit.Text) + "'";

    private static string Orphaned(List<Unit> units) =>
        string.Concat(units.FindAll(static unit => unit.Fate.Length > 0).ConvertAll(static unit => "  |  " + Named(unit) + unit.Fate));

    private static string Omitting(List<Unit> units, bool gated) =>
        "  |  re-issue the command in Bash without " + string.Join(" and ", units.ConvertAll(Named).Distinct(StringComparer.Ordinal))
        + ", everything else unchanged" + (gated ? ", and keep each && and || condition on it" : string.Empty);
}
