namespace TerseSharp.Core;

public sealed record DeclaredSurface(IReadOnlyList<DeclaredTool> Tools, DeclaredBudget? Budget);

public static class WorkingTreeSurface
{
    private static readonly SettledMemo<DeclaredSurface> Known = new();

    public static async Task<DeclaredSurface> ReadAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        if (Known.Find(workspace) is { } known)
            return known;

        var moment = Known.Before(workspace);
        var tools = await ToolSchemaSource.DeclaredAsync(workspace, cancellationToken).ConfigureAwait(false);
        var budget = tools.Count is 0 ? null : await ToolSurfaceBudget.DeclaredAsync(workspace, cancellationToken).ConfigureAwait(false);

        return Known.Keep(moment, new(tools, budget));
    }
}
