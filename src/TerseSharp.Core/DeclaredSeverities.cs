using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal readonly record struct DeclaredSeverities(CompilationOptions Options, AnalyzerConfigOptionsProvider Configs)
{
    private const string Every = "dotnet_analyzer_diagnostic.severity";

    public static DeclaredSeverities Of(Project project, Compilation compilation) =>
        new(compilation.Options, project.AnalyzerOptions.AnalyzerConfigOptionsProvider);

    public bool Silences(Diagnostic diagnostic, CancellationToken cancellationToken)
    {
        if (Options.SpecificDiagnosticOptions.GetValueOrDefault(diagnostic.Id) is ReportDiagnostic.Suppress)
            return true;

        if (diagnostic.Location.SourceTree is not { } tree)
            return false;

        return Options.SyntaxTreeOptionsProvider?.TryGetDiagnosticValue(tree, diagnostic.Id, cancellationToken, out var severity) is true
            ? severity is ReportDiagnostic.Suppress
            : IsNone(Configs.GetOptions(tree), diagnostic.Descriptor.Category);
    }

    private static bool IsNone(AnalyzerConfigOptions options, string category) =>
        (options.TryGetValue("dotnet_analyzer_diagnostic.category-" + category + ".severity", out var value) || options.TryGetValue(Every, out value))
        && value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase);
}
