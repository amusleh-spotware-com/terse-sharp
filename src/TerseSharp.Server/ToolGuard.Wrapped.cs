using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string PartlyReplaced = "TerseSharp guard: a script or a prefixed command in here runs what the terse-sharp MCP answers, so NOTHING in this command ran. Make the call below, and re-issue in Bash only what it does not answer.";

    private static readonly SearchValues<string> WrapperMarks = SearchValues.Create(
        ["sh", "env", "command", "builtin", "xargs", "parallel", "time", "nohup", "nice", "stdbuf", "setsid", "watch", "sudo", "exec", "foreach-object", "% {"],
        StringComparison.OrdinalIgnoreCase);

    private const int MaxNesting = 8;

    private readonly record struct Wrapping(string Text, string? Cwd, int Depth);

    private static GuardVerdict Decided(string command, string? cwd, int depth) => Wrapped(command, cwd, depth) ?? Ruled(command, cwd);

    private static GuardVerdict? Wrapped(string command, string? cwd, int depth)
    {
        if (depth >= MaxNesting || !command.AsSpan().ContainsAny(WrapperMarks))
            return null;

        var joined = Straightened(command);
        var settled = Resolved(joined, Bodiless(joined)) ?? joined;

        return Passes(settled).Select(text => Unwrapping(new Wrapping(text, cwd, depth))).FirstOrDefault(static refused => refused is not null);
    }

    private static GuardVerdict? Unwrapping(Wrapping wrapping)
    {
        var stages = Detached(Stages(wrapping.Text));
        var bodies = Opaque(stages, Embodied(stages, wrapping.Text));
        var refusals = Refusals(stages, bodies, wrapping);

        if (Refusing(refusals) is not (>= 0 and var at) || refusals[at] is not { } refused)
            return null;

        if (refused.Weight is not GuardWeight.Firm && HasWork(Staged(stages, wrapping.Text, wrapping.Cwd), refusals))
            return null;

        return Whole(refused, stages[at], stages.Count(static stage => !stage.Fed) > 1);
    }

    private static int Refusing(GuardVerdict?[] refusals) =>
        Array.FindIndex(refusals, static refusal => refusal is { Weight: GuardWeight.Firm }) is var firm and >= 0
            ? firm
            : Array.FindIndex(refusals, static refusal => refusal is not null);

    private static bool HasWork(Scene scene, GuardVerdict?[] refusals) =>
        !IsPerilous(scene) && Working(scene).Index().Any(entry => entry.Item && refusals[entry.Index] is null);

    private static GuardVerdict?[] Refusals(Stage[] stages, bool[] bodies, Wrapping wrapping)
    {
        var directories = Directories(wrapping.Text, wrapping.Cwd, stages.Length);
        var values = Assignments(wrapping.Text);
        var refusals = new GuardVerdict?[stages.Length];

        for (var index = 0; index < stages.Length; index++)
        {
            var place = directories is null ? new StageDirectory(wrapping.Cwd, false) : directories[index];
            var inner = bodies[index] ? null : Inner(stages[index].Text, values);
            var refused = inner is { } core ? Enclosed(core.Text, place, wrapping) : null;

            refusals[index] = inner is { Firmly: true } || stages[index].Fed ? OnlyFirm(refused) : refused;
        }

        return refusals;
    }

    private static GuardVerdict? OnlyFirm(GuardVerdict? refused) => refused is { Weight: GuardWeight.Firm } ? refused : null;

    private static GuardVerdict? Enclosed(string inner, StageDirectory place, Wrapping wrapping)
    {
        if (place.Adrift || Sited(inner, place.Here, wrapping.Cwd) is not { } sited)
            return null;

        var verdict = OnBash(sited, wrapping.Cwd, wrapping.Depth + 1);

        return verdict is { Denied: true } and not { Rewrite: not null, Weight: not GuardWeight.Firm } && !IsNap(verdict) ? verdict : null;
    }

    private static GuardVerdict Whole(GuardVerdict refused, Stage stage, bool beside)
    {
        var named = new Unit(string.Join(" | ", [stage.Text.Trim(), .. (stage.Feeds ?? []).Select(static feed => feed.Trim())]), string.Empty);

        return refused with
        {
            Reason = (refused.Rewrite is null ? refused.Reason : PartlyReplaced) + Nothing(beside, string.Empty),
            Routing = beside ? refused.Routing + Omitting([named], default) : refused.Routing,
            Rewrite = null,
        };
    }
}
