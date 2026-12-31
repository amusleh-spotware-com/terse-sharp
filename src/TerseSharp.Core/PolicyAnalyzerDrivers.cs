using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class PolicyAnalyzerDrivers(PolicyAnalyzerIds wanted, PolicyAnalyzerFaults faults)
{
    private readonly ConcurrentDictionary<Compilation, Lazy<CompilationWithAnalyzers>> byCompilation = new();

    public CompilationWithAnalyzers Of(Project project, Compilation compilation, ImmutableArray<DiagnosticAnalyzer> analyzers) =>
        byCompilation.GetOrAdd(compilation, held => new(() => wanted.Enabled(held).WithAnalyzers(analyzers, Settings(project)))).Value;

    private CompilationWithAnalyzersOptions Settings(Project project) =>
        new(project.AnalyzerOptions, onAnalyzerException: (cause, analyzer, _) => faults.Add(analyzer, cause), concurrentAnalysis: true, logAnalyzerExecutionTime: false);
}
