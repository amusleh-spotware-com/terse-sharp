using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record WidenedCompilation(Compilation Compilation, FrozenSet<string> Silent, string Signature)
{
    public static WidenedCompilation From(FileScope scope, PolicyAnalyzerIds wanted, string signature, CancellationToken cancellationToken)
    {
        var silent = SilentIds(scope, wanted, cancellationToken).ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        return new(silent.Count is 0 ? scope.Compilation : Enabled(scope.Compilation, silent, wanted), silent, signature);
    }

    public bool Answers(PolicyAnalyzerIds wanted, string signature) =>
        wanted.IsEmpty || string.Equals(Signature, signature, StringComparison.Ordinal);

    public FileScope Over(FileScope scope) => scope with { Compilation = Compilation };

    public bool IsSilent(Diagnostic diagnostic) => Silent.Contains(diagnostic.Id);

    public bool IsReported(Diagnostic diagnostic) => !Silent.Contains(diagnostic.Id);

    private static IEnumerable<string> SilentIds(FileScope scope, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        if (wanted.IsEmpty || AnalyzerReach.IsAnyMarkedGenerated(scope.Compilation, cancellationToken))
            return [];

        return ProjectDiagnostics.Producing(scope.Project, wanted.Actions.Keys)
            .SelectMany(static analyzer => AnalyzerReadings.Reported(analyzer))
            .Where(descriptor => wanted.Actions.ContainsKey(descriptor.Id))
            .GroupBy(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.All(descriptor => AnalyzerReach.IsSilentEverywhere(descriptor, scope.Compilation, cancellationToken)))
            .Select(static group => group.Key);
    }

    private static Compilation Enabled(Compilation compilation, FrozenSet<string> silent, PolicyAnalyzerIds wanted) => compilation.WithOptions(
        compilation.Options.WithSpecificDiagnosticOptions(compilation.Options.SpecificDiagnosticOptions.SetItems(
            silent.Select(id => KeyValuePair.Create(id, PolicyAnalyzerIds.Severity(wanted.Actions[id]))))));
}
