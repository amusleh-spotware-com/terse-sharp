using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public enum FixMode
{
    None,
    Usings,
    Style,
    Analyzers,
    All,
    Ci,
}

public readonly record struct FixScope(string? Path, bool ChangedOnly, TouchedLines? Touched = null);

public sealed record FixRequest(FixMode Mode, IReadOnlyList<string> Ids, DiagnosticSeverity Severity, bool Verify)
{
    public bool MirrorsCi { get; init; }

    public TouchedLines? Touched { get; init; }

    public bool AppliesCodeFixes => Mode is FixMode.Style or FixMode.Analyzers or FixMode.All or FixMode.Ci;

    public bool WithholdsVisibleShapeFixes => Mode is FixMode.All && !MirrorsCi;

    public bool CleansUsings => Mode is FixMode.Usings or FixMode.All;

    public bool Wants(Diagnostic diagnostic) =>
        diagnostic.Severity >= Severity
        && !diagnostic.IsSuppressed
        && (Ids.Count is 0 || DiagnosticIds.MatchesAny(diagnostic.Id, Ids))
        && InMode(diagnostic.Id)
        && (Touched?.Covers(diagnostic) ?? true);

    public bool Covers(string id) => InMode(id) && (Ids.Count is 0 || DiagnosticIds.MatchesAny(id, Ids));

    private bool InMode(string id) => Mode switch
    {
        FixMode.Style => IsStyle(id),
        FixMode.Analyzers => !IsStyle(id),
        _ => true,
    };

    private static bool IsStyle(string id) => id.StartsWith("IDE", StringComparison.Ordinal);

    public bool Reformats => Mode is not (FixMode.Style or FixMode.Analyzers or FixMode.Ci);
}
