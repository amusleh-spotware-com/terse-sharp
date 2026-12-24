namespace TerseSharp.Server;

public static partial class DotnetRunner
{
    internal static TerseError? StaleRefusal(WorkspaceTarget workspace, TestRunRequest request)
    {
        if (request.AllowStale || !request.Scope.MatchesTheLoadedModel)
            return null;

        return Stale(workspace, request) is [var first, ..] stale
            ? Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"noBuild=true would run {stale.Length} binary(ies) older than their sources: {Aged(first, workspace.Root)}"),
                "drop noBuild=true to build and run, or pass force=true to run the old binary anyway")
            : null;
    }

    private static StaleBinary[] Stale(WorkspaceTarget workspace, TestRunRequest request) => !request.NoBuild || workspace.Stale.IsDefaultOrEmpty
        ? []
        : [.. workspace.Stale.Where(binary => Ran(binary, request.Invocations, workspace)).DistinctBy(binary => binary.ProjectPath, StringComparer.OrdinalIgnoreCase)];

    private static string Aged(StaleBinary binary, string root) => string.Create(
        CultureInfo.InvariantCulture,
        $"{Path.GetFileNameWithoutExtension(binary.ProjectPath)} - {Relative(binary.NewestInput, root)} changed {Behind(binary.Behind)} after {Relative(binary.OutputPath, root)} was built{BuiltOutputs.Fresher(binary, root)}");
}
