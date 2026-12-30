namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static GuardVerdict? Trailing(string command, string? cwd)
    {
        var written = Pipelines(command);
        var judged = Judging(written.FindAll(static pipeline => !Blank(pipeline)), command, cwd);
        var first = judged.FindIndex(static entry => entry.Verdict.Denied);

        if (first <= 0 || written.Exists(Dangling))
            return null;

        var kept = judged.GetRange(0, first);
        var dropped = judged.GetRange(first, judged.Count - first);

        return Detachable(kept, dropped) ? Detaching(kept, dropped) : null;
    }

    private static GuardVerdict Detaching(List<Judgement> kept, List<Judgement> dropped)
    {
        var total = kept.Count + dropped.Count;

        return dropped[0].Verdict with
        {
            Reason = Anded(dropped[0]) ? Suffixed(dropped, total) : Followed(dropped, total),
            Routing = Routes(dropped),
            Weight = Firmest(dropped.Select(static entry => entry.Verdict)),
            Rewrite = Rejoined(kept.ConvertAll(static entry => entry.Pipeline)),
        };
    }

    private static bool Detachable(List<Judgement> kept, List<Judgement> dropped) =>
        kept[1..].TrueForAll(Anded) && Separated(dropped) && Settled(kept, dropped);

    private static bool Separated(List<Judgement> dropped) => !Anded(dropped[0]) || dropped.TrueForAll(Anded);

    private static bool Anded(Judgement entry) => entry.Pipeline.Lead is "&&";

    private static bool Dangling(Pipeline pipeline) => Blank(pipeline) && pipeline.Lead is "&&";

    private static bool Blank(Pipeline pipeline) => pipeline.Text.AsSpan().IsWhiteSpace();

    private static string Followed(List<Judgement> dropped, int total)
    {
        var names = string.Join(" and ", dropped.ConvertAll(static entry => "'" + entry.Pipeline.Text.Trim() + "'"));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"TerseSharp guard: this '&&' chain RAN without the reads after it - {dropped.Count} of its {total} parts were stripped off its end, {names}, because the terse-sharp MCP answers them. They followed a ';' or a new line, so they did not depend on the chain: make the calls below whether it succeeded or not. The exit code is now the chain's own. Do not re-issue the quoted commands in Bash.");
    }
}
