using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class BaselinePair(Compilation before, Compilation after, ImmutableArray<Diagnostic> reported)
{
    private readonly HashSet<string> warned = [with(StringComparer.Ordinal), .. reported.Where(static diagnostic => FieldUses.Warnings.Contains(diagnostic.Id)).Select(Name)];
    private readonly bool silenced = FieldUses.Warnings.Any(id => before.Options.SpecificDiagnosticOptions.GetValueOrDefault(id) is ReportDiagnostic.Suppress or ReportDiagnostic.Hidden);

    public Compilation Before => before;

    public Compilation After => after;

    public ImmutableArray<Diagnostic> Reported => reported;

    public bool Warns(ISymbol field) => warned.Contains(field.Name);

    public bool Tells(ISymbol field) => !silenced && field.DeclaringSyntaxReferences.All(reference => IsTold(reference.SyntaxTree));

    private bool IsTold(SyntaxTree tree) =>
        !FieldPragmas.Hides(tree.GetRoot())
        && (before.Options.SyntaxTreeOptionsProvider is not { } provider || !FieldUses.Warnings.Any(id => provider.TryGetDiagnosticValue(tree, id, CancellationToken.None, out var severity) && severity is ReportDiagnostic.Suppress or ReportDiagnostic.Hidden));

    private static string Name(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree?.GetText().ToString(diagnostic.Location.SourceSpan) ?? string.Empty;
}
