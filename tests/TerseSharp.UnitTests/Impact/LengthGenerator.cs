using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.UnitTests.Impact;

internal sealed class LengthGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterSourceOutput(
        context.CompilationProvider.Select(static (compilation, token) => Value(compilation, token)),
        static (output, value) => output.AddSource("Length.g.cs", "public static class Length { public const byte Value = " + value + "; }"));

    private static string Value(Compilation compilation, CancellationToken token) =>
        compilation.SyntaxTrees.Any(tree => tree.GetText(token).ToString().Contains("1111", StringComparison.Ordinal)) ? "300" : "3";
}

internal sealed class MemberGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterSourceOutput(
        context.CompilationProvider.Select(static (compilation, _) => compilation.GetTypeByMetadataName("T")?.GetMembers().Length ?? 0),
        static (output, count) => output.AddSource("Members.g.cs", "public static class Members { public const byte Count = " + (count > 3 ? "300" : "3") + "; }"));
}

internal sealed class EchoGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterSourceOutput(
        context.AdditionalTextsProvider.Select(static (file, token) => file.GetText(token)?.ToString() ?? string.Empty).Collect(),
        static (output, texts) => output.AddSource("Echo.g.cs", string.Concat(texts)));
}

internal sealed class GeneratorReference(ISourceGenerator generator) : AnalyzerReference
{
    public override string? FullPath => null;

    public override object Id => generator;

    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];

    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];

    public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => [generator];

    public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => [generator];
}
