using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record PolicyAnalyzerIds(FrozenDictionary<string, PolicyAction> Actions, FrozenSet<string> Named)
{
    public static PolicyAnalyzerIds None { get; } = new([], []);

    public bool IsEmpty => Actions.Count is 0;

    public static PolicyAnalyzerIds From(PolicyOptions options) =>
        new(options.AnalyzerActions(), options.Analyzers.Keys.ToFrozenSet(StringComparer.OrdinalIgnoreCase));

    public static PolicyAnalyzerIds Asked(PolicyOptions options, IReadOnlyList<string> ids) => (options.Active, ids) switch
    {
        (false, _) => None,
        (true, []) => From(options),
        _ => From(options).Among(ids),
    };

    public Compilation Enabled(Compilation compilation) => compilation.WithOptions(compilation.Options
        .WithSyntaxTreeOptionsProvider(null)
        .WithSpecificDiagnosticOptions(Actions.Select(static entry => KeyValuePair.Create(entry.Key, Severity(entry.Value))))
        .WithGeneralDiagnosticOption(ReportDiagnostic.Default));

    public bool Judges(Diagnostic diagnostic, DeclaredSeverities declared, CancellationToken cancellationToken) =>
        Actions.ContainsKey(diagnostic.Id)
        && (Named.Contains(diagnostic.Id) || !declared.Silences(diagnostic, cancellationToken));

    private PolicyAnalyzerIds Among(IReadOnlyList<string> ids) => this with
    {
        Actions = Actions.Where(entry => DiagnosticIds.MatchesAny(entry.Key, ids)).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
    };

    public static ReportDiagnostic Severity(PolicyAction action) => action is PolicyAction.Reject ? ReportDiagnostic.Warn : ReportDiagnostic.Info;

    public string Signature() => string.Join(';', Actions.Select(static entry => entry.Key + "=" + entry.Value.ToString()).Order(StringComparer.Ordinal));
}
