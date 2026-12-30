using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class FileDiagnostics
{
    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<SyntaxTree, ImmutableArray<Diagnostic>>> Answered = [];

    public static ImmutableArray<Diagnostic> Of(FileScope scope, CancellationToken cancellationToken)
    {
        var known = Answered.GetValue(scope.Compilation, static _ => []);
        var found = ImmutableArray.CreateBuilder<Diagnostic>();

        foreach (var tree in scope.Trees)
        {
            if (!known.TryGetValue(tree, out var reported))
                known[tree] = reported = Reported(scope.Compilation.GetSemanticModel(tree), cancellationToken);

            if (reported.IsDefault)
                return default;

            found.AddRange(reported);
        }

        return found.DrainToImmutable();
    }

    private static ImmutableArray<Diagnostic> Reported(SemanticModel model, CancellationToken cancellationToken)
    {
        var reported = model.GetDiagnostics(cancellationToken: cancellationToken);

        return reported.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error)
            || WholeOnly.MayReport(model, cancellationToken)
            || !UnusedFields.AreRuledOut(model, cancellationToken)
                ? default
                : reported;
    }
}
