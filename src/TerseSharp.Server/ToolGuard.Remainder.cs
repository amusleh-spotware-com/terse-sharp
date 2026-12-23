namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const int MaxReissued = 240;

    private static GuardVerdict[] Verdicts(Stage[] judged, string command, string? cwd)
    {
        var bodies = Opaque(judged, Embodied(judged, command));
        var compound = judged.Length > 1;
        var unfenceable = compound ? Unfenceable(command) : string.Empty;
        var directories = Directories(command, cwd, judged.Length);
        var verdicts = new GuardVerdict[judged.Length];

        for (var index = 0; index < judged.Length; index++)
        {
            var stage = judged[index];
            var directory = directories is null ? new StageDirectory(cwd, false) : directories[index];

            verdicts[index] = bodies[index]
                ? Allowed
                : Denial(stage with { Text = Unkeyworded(stage.Text), Adrift = directory.Adrift, Origin = cwd }, directory.Here, compound, unfenceable);
        }

        return verdicts;
    }

    private static bool[] Replacements(Stage[] judged, GuardVerdict[] verdicts)
    {
        var replaced = new bool[judged.Length];

        for (var index = 0; index < judged.Length; index++)
            replaced[index] = verdicts[index].Denied || (index > 0 && replaced[index - 1] && Filtering(judged[index]));

        return replaced;
    }

    private static bool Filtering(Stage stage) => stage.Fed && Filters(stage.Text);

    private static List<Placement> Remaining(Stage[] judged, Placement[] placed, bool[] replaced)
    {
        List<Placement> allowed = [with(placed.Length)];
        var attached = false;

        for (var index = 0; index < placed.Length; index++)
        {
            var piped = judged[index].Fed && attached && !replaced[index];

            attached = piped ? Extended(allowed, placed[index]) : Listed(allowed, placed[index], attached, replaced[index]);
        }

        return allowed;
    }

    private static bool Extended(List<Placement> allowed, Placement stage)
    {
        allowed[^1] = allowed[^1] with { Span = allowed[^1].Span.Start..stage.Span.End, Opens = allowed[^1].Opens || stage.Opens };

        return true;
    }

    private readonly record struct Joint(bool Anded, bool Gated);

    private static Joint Joining(string command, bool[] replaced)
    {
        var masked = Masked(command);
        var conditional = masked.Contains("&&", StringComparison.Ordinal) || masked.Contains("||", StringComparison.Ordinal);

        return new(AndedOrPiped(command), conditional && Array.IndexOf(replaced, true) < Array.LastIndexOf(replaced, false));
    }

    private static string Reissue(GuardVerdict[] verdicts, List<string> parts, Joint joint)
    {
        var made = string.Join("  then  ", verdicts.Where(static verdict => verdict.Denied).Select(static verdict => verdict.Routing).OfType<string>().Distinct(StringComparer.Ordinal));
        var rest = Carried(parts, joint.Anded);

        return (rest.Count, joint.Anded) switch
        {
            (0, _) => made,
            (_, true) => made + "  then re-issue the allowed remainder in Bash" + (joint.Gated ? ", only if the replaced part before it held" : string.Empty) + ": " + string.Join(" && ", rest),
            _ => made + "  |  not replaced, " + (joint.Gated ? "keep each && and || condition on the replaced part and " : string.Empty) + "re-issue each in Bash as it stands: " + string.Join("  |  ", rest),
        };
    }

    private static List<string> Carried(List<string> parts, bool anded)
    {
        List<string> carried = [with(parts.Count)];
        var moves = string.Empty;

        foreach (var part in parts)
        {
            if (Moving(part))
                moves += part + " && ";
            else if (!Exits(part))
                carried.Add((anded && carried.Count > 0 ? string.Empty : moves) + Abridged(part));
        }

        return carried;
    }

    private static string Abridged(string part)
    {
        var line = part.IndexOf('\n', StringComparison.Ordinal);

        return part.Length <= MaxReissued || line < 0
            ? part
            : string.Create(CultureInfo.InvariantCulture, $"{part.AsSpan(0, line).TrimEnd()} ... ({part.AsSpan().Count('\n')} more lines, unchanged)");
    }

    private static string Directive(string routing) => routing.StartsWith("  ", StringComparison.Ordinal)
        ? "No terse call fits it as written. " + routing.TrimStart(' ', '|')
        : "Call this instead: " + routing + SchemaLoad.For(routing);
}
