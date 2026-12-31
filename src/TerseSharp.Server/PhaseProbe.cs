using System.Diagnostics;

namespace TerseSharp.Server;

internal static class PhaseProbe
{
    public static async Task<PhaseLatency> MeasureAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        if (WidestSource.Of(workspace) is not { FilePath: { Length: > 0 } path } document)
            return new PhaseLatency(string.Empty, 0, 0, 0, 0);

        var diffing = TimedAsync(() => GitRunner.ReadAsync(workspace.Root, ["diff", "--stat"], cancellationToken));
        var realize = await TimedAsync(() => document.Project.GetCompilationAsync(cancellationToken)).ConfigureAwait(false);
        var outline = await TimedAsync(() => OutlineService.FileAsync(workspace, path, true, "short", false, cancellationToken)).ConfigureAwait(false);
        var gate = await TimedAsync(() => EditGate.ApplyAsync(
            workspace,
            workspace.Solution,
            [document.Id],
            new EditOptions("doctor", DryRun: true, AllowErrors: false, AllowPolicy: true),
            cancellationToken)).ConfigureAwait(false);
        EditGate.ForgetErrorSites(workspace.Root);

        return new PhaseLatency(PositionFormat.Relative(workspace.Root, path), realize, outline, gate, await diffing.ConfigureAwait(false));
    }

    private static async Task<double> TimedAsync<TResult>(Func<Task<TResult>> phase)
    {
        var stopwatch = Stopwatch.StartNew();

        _ = await phase().ConfigureAwait(false);

        return stopwatch.Elapsed.TotalMilliseconds;
    }
}
