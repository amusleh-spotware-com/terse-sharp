namespace TerseSharp.Core;

public sealed record WorkspaceLoadResult(
    string SolutionPath,
    int ProjectCount,
    int DocumentCount,
    long ElapsedMilliseconds,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> Warnings,
    string? TargetFramework = null,
    UnresolvedAnalyzers? Analyzers = null,
    IReadOnlyList<string>? ConfigurationMismatches = null,
    IReadOnlyList<SeverityRemap>? SeverityRemaps = null,
    IReadOnlyList<string>? RestoreMissing = null,
    WorkspaceEviction? Eviction = null,
    string? Configuration = null)
{
    public string? Displaced { get; init; }

    public LoadAxes Axes => new(TargetFramework, Configuration);

    public UnresolvedAnalyzers Unresolved => Analyzers ?? UnresolvedAnalyzers.None;

    public IReadOnlyList<string> Mismatched => ConfigurationMismatches ?? [];

    public IReadOnlyList<SeverityRemap> Remapped => SeverityRemaps ?? [];

    public IReadOnlyList<string> Unrestored => RestoreMissing ?? [];
}
