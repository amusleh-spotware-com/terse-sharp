namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string AsWritten = "TerseSharp guard: this command runs as written. For the read in it, next time call: ";

    private readonly record struct Scene(Stage[] Stages, GuardVerdict[] Verdicts, bool[] Bodies, string? Cwd);

    private readonly record struct Outcome(GuardVerdict[] Verdicts, bool[] Works);

    private static Outcome Weighing(Scene scene)
    {
        if (!Array.Exists(scene.Verdicts, static verdict => verdict is { Denied: true, Weight: not GuardWeight.Firm }))
            return new(scene.Verdicts, new bool[scene.Verdicts.Length]);

        if (IsPerilous(scene))
            return new(scene.Verdicts, new bool[scene.Verdicts.Length]);

        var works = Working(scene);
        var beside = Array.IndexOf(works, true) >= 0;

        return new(Array.ConvertAll(scene.Verdicts, verdict => Lightened(verdict, beside)), works);
    }

    private static GuardVerdict Lightened(GuardVerdict verdict, bool beside) => verdict switch
    {
        { Denied: true, Weight: GuardWeight.Plain } => Allowed,
        { Denied: true, Weight: GuardWeight.Cheap } when beside => Allowed,
        _ => verdict,
    };

    private static bool[] Working(Scene scene) =>
        [.. scene.Stages.Index().Select(entry => Stands(scene, entry.Index) && IsWork(scene.Stages, entry.Index))];

    private static bool IsPerilous(Scene scene) =>
        scene.Stages.Index().Any(entry => Stands(scene, entry.Index) && IsHazard(entry.Item, scene.Cwd, 0));

    private static bool Stands(Scene scene, int index) =>
        !scene.Bodies[index] && scene.Verdicts[index] is { Denied: false } or { Weight: GuardWeight.Plain };

    private static GuardVerdict Combined(GuardVerdict[] verdicts) => Array.Find(verdicts, static verdict => verdict.Denied) is { } refused
        ? refused with { Weight = Firmest(verdicts) }
        : Allowed;

    private static GuardWeight Firmest(IEnumerable<GuardVerdict> verdicts) =>
        verdicts.Where(static verdict => verdict.Denied).Select(static verdict => verdict.Weight).DefaultIfEmpty(GuardWeight.Firm).Min();
}
