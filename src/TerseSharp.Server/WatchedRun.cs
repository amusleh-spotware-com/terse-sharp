using System.Collections.Frozen;

namespace TerseSharp.Server;

public readonly record struct WatchedRun(
    Func<Task<string>> Run,
    Func<IReadOnlyList<string>>? Roots = null,
    Func<IReadOnlyList<string>, Task<FrozenSet<string>>>? Outside = null)
{
    public static WatchedRun From(
        Func<Task<string>> run,
        Func<IReadOnlyList<string>>? roots = null,
        Func<IReadOnlyList<string>, Task<FrozenSet<string>>>? outside = null) => new(run, roots, outside);

    public async Task<string> InvokeAsync()
    {
        var before = EditPulse.Material;
        var verdict = await Run().ConfigureAwait(false);
        var after = EditPulse.Material;
        var outside = Outside is null || after == before
            ? null
            : await Outside(EditPulse.Written(before, after)).ConfigureAwait(false);

        return StaleRun.Annotated(verdict, before, after, Roots?.Invoke(), outside);
    }
}
