using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string PartlyReplaced = "TerseSharp guard: a script or a prefixed command in here runs what the terse-sharp MCP answers, so NOTHING in this command ran. Make the call below, and re-issue in Bash only what it does not answer.";

    private static readonly SearchValues<string> WrapperMarks = SearchValues.Create(["sh", "env", "command", "builtin"], StringComparison.Ordinal);

    private static GuardVerdict Decided(string command, string? cwd) => Wrapped(command, cwd) ?? Ruled(command, cwd);

    private static GuardVerdict? Wrapped(string command, string? cwd)
    {
        if (!command.AsSpan().ContainsAny(WrapperMarks))
            return null;

        var stages = Detached(Stages(command));
        var bodies = Opaque(stages, Embodied(stages, command));
        var directories = Directories(command, cwd, stages.Length);

        for (var index = 0; index < stages.Length; index++)
        {
            var place = directories is null ? new StageDirectory(cwd, false) : directories[index];

            if (!bodies[index] && Enclosed(stages[index], place, cwd) is { } refused)
                return Whole(refused, stages[index], stages.Count(static stage => !stage.Fed) > 1);
        }

        return null;
    }

    private static GuardVerdict? Enclosed(Stage stage, StageDirectory place, string? cwd)
    {
        var inner = stage.Fed || place.Adrift ? null : Unwrapped(stage.Text);

        if (inner is null)
            return null;

        var located = string.Equals(place.Here, cwd, StringComparison.Ordinal) ? inner : "cd '" + place.Here + "'\n" + inner;
        var verdict = OnBash(located, cwd);

        return verdict.Denied && !IsNap(verdict) ? verdict : null;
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
