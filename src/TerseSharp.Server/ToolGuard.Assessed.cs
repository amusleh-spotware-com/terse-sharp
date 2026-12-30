namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private readonly record struct Part(string Text, StageDirectory Place);

    private readonly record struct Assessment(GuardVerdict Raw, GuardVerdict Settled);

    private static Assessment[] Assessed(Part[] parts, string command, string? cwd)
    {
        var stages = Array.ConvertAll(parts, static part => Stages(part.Text));
        Stage[] all = [.. stages.SelectMany(static group => group)];
        GuardVerdict[] raw = [.. parts.Index().SelectMany(part => stages[part.Index].Select(stage => Placed(stage, part.Item.Place, cwd)))];
        var settled = Weighing(new Scene(all, raw, Embodied(all, command), cwd)).Verdicts;

        return [.. Spans(stages).Select(span => new Assessment(Combined(raw[span]), Combined(settled[span])))];
    }

    private static IEnumerable<Range> Spans(Stage[][] groups)
    {
        var start = 0;

        foreach (var group in groups)
        {
            yield return start..(start + group.Length);
            start += group.Length;
        }
    }

    private static GuardVerdict Placed(Stage stage, StageDirectory place, string? cwd) =>
        Denial(stage with { Text = Unkeyworded(stage.Text), Adrift = place.Adrift, Origin = cwd }, place.Here, false);

    private static List<Judgement> Judging(List<Pipeline> written, string command, string? cwd)
    {
        var directories = Directories(command, cwd, written.Count);
        Part[] parts = [.. written.Index().Select(entry => new Part(entry.Item.Text, directories is null ? new(cwd, false) : directories[entry.Index]))];
        var assessed = Assessed(parts, command, cwd);

        return [.. written.Index().Select(entry => new Judgement(entry.Item, assessed[entry.Index].Settled, assessed[entry.Index].Raw))];
    }
}
