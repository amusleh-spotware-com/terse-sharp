using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Diagnostics.Telemetry;

namespace TerseSharp.Core;

internal static class AnalyzerReach
{
    private const string FileLocalAssemblies = "Microsoft.CodeAnalysis.";
    private const string ReportsNoFileAtTheEnd = "CSharpRemoveUnnecessaryImportsDiagnosticAnalyzer";
    private const string CustomSeverity = "CustomSeverityConfigurable";
    private const string EverySeverity = "dotnet_analyzer_diagnostic.severity";

    public static bool IsFileLocal(DiagnosticAnalyzer analyzer) =>
        analyzer.GetType().Assembly.FullName is { } name && name.StartsWith(FileLocalAssemblies, StringComparison.Ordinal);

    public static bool FinishesWithTheCompilation(DiagnosticAnalyzer analyzer, AnalyzerTelemetryInfo actions) =>
        actions.CompilationActionsCount + actions.CompilationEndActionsCount > 0 && analyzer.GetType().Name is not ReportsNoFileAtTheEnd;

    public static bool IsHeard(DiagnosticAnalyzer analyzer, FileScope scope, CancellationToken cancellationToken)
    {
        foreach (var descriptor in AnalyzerReadings.Reported(analyzer))
        {
            foreach (var tree in scope.Trees)
            {
                if (IsHeard(descriptor, scope.Compilation.Options, tree, cancellationToken))
                    return true;
            }
        }

        return false;
    }

    public static bool IsToldByTheProject(DiagnosticDescriptor descriptor, FileScope scope, CancellationToken cancellationToken)
    {
        var options = scope.Compilation.Options;

        if (IsStyle(descriptor.Id) || HasFixedSeverity(descriptor) || options.GeneralDiagnosticOption is ReportDiagnostic.Suppress)
            return false;

        foreach (var tree in scope.Trees)
        {
            if (!IsHeard(descriptor, options, tree, cancellationToken) || IsSetInBulk(descriptor, scope, tree) || IsMarkedGenerated(options, tree, cancellationToken))
                return false;
        }

        return true;
    }

    public static bool IsSilentEverywhere(DiagnosticDescriptor descriptor, Compilation compilation, CancellationToken cancellationToken)
    {
        if (IsStyle(descriptor.Id))
            return false;

        foreach (var tree in compilation.SyntaxTrees)
        {
            if (IsHeard(descriptor, compilation.Options, tree, cancellationToken))
                return false;
        }

        return true;
    }

    public static bool IsAnyMarkedGenerated(Compilation compilation, CancellationToken cancellationToken) =>
        compilation.SyntaxTrees.Any(tree => IsMarkedGenerated(compilation.Options, tree, cancellationToken));

    private static bool IsHeard(DiagnosticDescriptor descriptor, CompilationOptions options, SyntaxTree tree, CancellationToken cancellationToken) =>
        HasFixedSeverity(descriptor) || (Declared(descriptor.Id, options, tree, cancellationToken) is { } declared
            ? declared is not ReportDiagnostic.Suppress
            : descriptor.IsEnabledByDefault);

    private static ReportDiagnostic? Declared(string id, CompilationOptions options, SyntaxTree tree, CancellationToken cancellationToken)
    {
        if (options.SpecificDiagnosticOptions.TryGetValue(id, out var named) && named is not ReportDiagnostic.Default)
            return named;

        return options.SyntaxTreeOptionsProvider is { } provider
            && (provider.TryGetDiagnosticValue(tree, id, cancellationToken, out var severity) || provider.TryGetGlobalDiagnosticValue(id, cancellationToken, out severity))
                ? severity
                : null;
    }

    private static bool HasFixedSeverity(DiagnosticDescriptor descriptor)
    {
        foreach (var tag in descriptor.CustomTags)
        {
            if (tag is WellKnownDiagnosticTags.NotConfigurable or WellKnownDiagnosticTags.Compiler or CustomSeverity)
                return true;
        }

        return false;
    }

    private static bool IsSetInBulk(DiagnosticDescriptor descriptor, FileScope scope, SyntaxTree tree)
    {
        var options = scope.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(tree);

        return options.TryGetValue(EverySeverity, out _) || options.TryGetValue("dotnet_analyzer_diagnostic.category-" + descriptor.Category + ".severity", out _);
    }

    private static bool IsMarkedGenerated(CompilationOptions options, SyntaxTree tree, CancellationToken cancellationToken) =>
        options.SyntaxTreeOptionsProvider?.IsGenerated(tree, cancellationToken) is not (null or GeneratedKind.Unknown);

    private static bool IsStyle(string id) => id.StartsWith("IDE", StringComparison.Ordinal);
}
