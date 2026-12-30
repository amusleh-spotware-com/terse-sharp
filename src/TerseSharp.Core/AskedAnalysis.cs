using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class AskedAnalysis
{
    public static async Task<ImmutableArray<Diagnostic>> ReportedAsync(FileScope scope, ImmutableArray<DiagnosticAnalyzer> analyzers, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var widened = AnalyzerMemo.Of(scope).Variants.Widen(scope, wanted, cancellationToken);
        var found = await ScopedAnalysis.FoundAsync(widened.Over(scope), analyzers, cancellationToken).ConfigureAwait(false);
        var pass = new Pass(scope, widened, [.. found.Where(widened.IsReported)], [.. found.Where(widened.IsSilent)]);
        var asked = await AskedAsync(pass, wanted, cancellationToken).ConfigureAwait(false);
        var held = pass.Reported.ToLookup(static diagnostic => (diagnostic.Id, diagnostic.Location));
        var raised = asked.Where(diagnostic => held[(diagnostic.Id, diagnostic.Location)].All(known => known.Severity < diagnostic.Severity)).ToArray();
        var replaced = raised.Select(static diagnostic => (diagnostic.Id, diagnostic.Location)).ToHashSet();

        return [.. pass.Reported.Where(diagnostic => !replaced.Contains((diagnostic.Id, diagnostic.Location))), .. raised];
    }

    private static async Task<ImmutableArray<Diagnostic>> AskedAsync(Pass pass, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var analyzers = wanted.IsEmpty ? [] : ProjectDiagnostics.Producing(pass.Scope.Project, wanted.Actions.Keys);

        if (analyzers.IsEmpty)
            return [];

        var found = await EnabledAsync(pass, analyzers, wanted, cancellationToken).ConfigureAwait(false);
        var declared = DeclaredSeverities.Of(pass.Scope.Project, pass.Scope.Compilation);

        return
        [
            .. found
                .Where(diagnostic => wanted.Judges(diagnostic, declared, cancellationToken))
                .GroupBy(static diagnostic => diagnostic.Location.SourceTree)
                .SelectMany(inFile => PolicyAnalyzers.OutsideQueries(inFile, pass.Scope.Compilation, cancellationToken)),
        ];
    }

    private static async Task<IEnumerable<Diagnostic>> EnabledAsync(Pass pass, ImmutableArray<DiagnosticAnalyzer> analyzers, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var enabled = pass.Scope with { Compilation = AnalyzerMemo.Of(pass.Scope).Variants.Enabled(wanted, pass.Scope.Compilation) };
        var told = Told(pass, analyzers, wanted, cancellationToken);
        ImmutableArray<DiagnosticAnalyzer> untold = [.. analyzers.Where(analyzer => AnalyzerReadings.Reported(analyzer).Any(descriptor => wanted.Actions.ContainsKey(descriptor.Id) && !told.Contains(descriptor.Id)))];
        var found = await ScopedAnalysis.FoundAsync(enabled, untold, cancellationToken).ConfigureAwait(false);

        return found
            .Where(diagnostic => !told.Contains(diagnostic.Id))
            .Concat(CompilationWithAnalyzers.GetEffectiveDiagnostics([.. pass.Reported.Where(diagnostic => told.Contains(diagnostic.Id)), .. pass.Silent], enabled.Compilation));
    }

    private static HashSet<string> Told(Pass pass, ImmutableArray<DiagnosticAnalyzer> analyzers, PolicyAnalyzerIds wanted, CancellationToken cancellationToken) => analyzers
        .SelectMany(static analyzer => AnalyzerReadings.Reported(analyzer))
        .Where(descriptor => wanted.Actions.ContainsKey(descriptor.Id))
        .GroupBy(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase)
        .Where(group => pass.Widened.Silent.Contains(group.Key) || group.All(descriptor => AnalyzerReach.IsToldByTheProject(descriptor, pass.Scope, cancellationToken)))
        .Select(static group => group.Key)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private sealed record Pass(FileScope Scope, WidenedCompilation Widened, ImmutableArray<Diagnostic> Reported, ImmutableArray<Diagnostic> Silent);
}
