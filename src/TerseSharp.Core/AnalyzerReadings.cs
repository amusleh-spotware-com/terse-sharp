using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal readonly record struct AnalyzerFault(DiagnosticAnalyzer Analyzer, Exception Cause);

internal static class AnalyzerReadings
{
    public static ImmutableArray<DiagnosticDescriptor> Reported(DiagnosticAnalyzer analyzer) =>
        FaultOf(analyzer) is null ? analyzer.SupportedDiagnostics : [];

    public static ImmutableArray<SuppressionDescriptor> Suppressed(DiagnosticSuppressor suppressor) =>
        FaultOf(suppressor) is null ? suppressor.SupportedSuppressions : [];

    public static IEnumerable<AnalyzerFault> Unreadable(Project project)
    {
        foreach (var analyzer in ProjectDiagnostics.Analyzers(project))
        {
            if (FaultOf(analyzer) is { } cause)
                yield return new(analyzer, cause);
        }
    }

    private static Exception? FaultOf(DiagnosticAnalyzer analyzer)
    {
        try
        {
            _ = analyzer.SupportedDiagnostics.Length;
            _ = (analyzer as DiagnosticSuppressor)?.SupportedSuppressions.Length;

            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return exception;
        }
    }
}
