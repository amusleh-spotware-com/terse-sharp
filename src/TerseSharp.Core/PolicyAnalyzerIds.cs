using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record PolicyAnalyzerIds(FrozenDictionary<string, PolicyAction> Actions, FrozenSet<string> Named)
{
    public static PolicyAnalyzerIds None { get; } = new([], []);

    public bool IsEmpty => Actions.Count is 0;

    public static PolicyAnalyzerIds From(PolicyOptions options) =>
        new(options.AnalyzerActions(), options.Analyzers.Keys.ToFrozenSet(StringComparer.OrdinalIgnoreCase));

    public static PolicyAnalyzerIds Asked(PolicyOptions options, IReadOnlyList<string> ids) =>
        options.Active && ids.Count > 0 ? From(options).Among(ids) : None;

    public Compilation Enabled(Compilation compilation) => compilation.WithOptions(compilation.Options
        .WithSyntaxTreeOptionsProvider(null)
        .WithSpecificDiagnosticOptions(Actions.Select(static entry => KeyValuePair.Create(entry.Key, entry.Value is PolicyAction.Reject ? ReportDiagnostic.Warn : ReportDiagnostic.Info)))
        .WithGeneralDiagnosticOption(ReportDiagnostic.Default));

    public bool Judges(Diagnostic diagnostic, CompilationOptions declared, CancellationToken cancellationToken) =>
        Actions.ContainsKey(diagnostic.Id)
        && (Named.Contains(diagnostic.Id) || !IsSilenced(diagnostic, declared, cancellationToken));

    private PolicyAnalyzerIds Among(IReadOnlyList<string> ids) => this with
    {
        Actions = Actions.Where(entry => DiagnosticIds.MatchesAny(entry.Key, ids)).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
    };

    private static bool IsSilenced(Diagnostic diagnostic, CompilationOptions declared, CancellationToken cancellationToken) =>
        declared.SpecificDiagnosticOptions.GetValueOrDefault(diagnostic.Id) is ReportDiagnostic.Suppress
        || SeverityOf(diagnostic, declared.SyntaxTreeOptionsProvider, cancellationToken) is ReportDiagnostic.Suppress;

    private static ReportDiagnostic SeverityOf(Diagnostic diagnostic, SyntaxTreeOptionsProvider? provider, CancellationToken cancellationToken) =>
        diagnostic.Location.SourceTree is { } tree && provider?.TryGetDiagnosticValue(tree, diagnostic.Id, cancellationToken, out var severity) is true
            ? severity
            : ReportDiagnostic.Default;
}
