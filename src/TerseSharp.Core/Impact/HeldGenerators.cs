using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.Impact;

internal static class HeldGenerators
{
    private static readonly ConditionalWeakTable<Compilation, Task<GeneratorDriver>> Unprompted = [];
    private static readonly ConditionalWeakTable<Compilation, Task<GeneratorDriver>> Prompted = [];

    public static async Task<bool> AreSameAsync(EditedProject project, CancellationToken cancellationToken)
    {
        if (await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before || await project.After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } after)
            return false;

        var prompted = await GeneratedSources.IsPromptedAsync(project.Before, cancellationToken).ConfigureAwait(false) || await GeneratedSources.IsPromptedAsync(project.After, cancellationToken).ConfigureAwait(false);
        var generated = await GeneratedSources.TreesAsync(project.Before, cancellationToken).ConfigureAwait(false);
        var paths = generated.Select(static tree => tree.FilePath).ToHashSet(StringComparer.Ordinal);
        var driver = await (prompted ? Prompted : Unprompted).GetValue(before, compilation => Task.Run(() => Created(project.Before, prompted).RunGenerators(Written(compilation, paths), CancellationToken.None), CancellationToken.None)).WaitAsync(cancellationToken).ConfigureAwait(false);

        return AreSame(driver, driver.RunGenerators(Written(after, paths), cancellationToken), cancellationToken);
    }

    private static Compilation Written(Compilation compilation, HashSet<string> generated) =>
        compilation.RemoveSyntaxTrees(compilation.SyntaxTrees.Where(tree => generated.Contains(tree.FilePath)));

    private static CSharpGeneratorDriver Created(Project project, bool prompted) => CSharpGeneratorDriver.Create(
        project.AnalyzerReferences.Where(reference => prompted || !GeneratorPrompt.Awaited(project, reference)).SelectMany(static reference => reference.GetGenerators(LanguageNames.CSharp)),
        project.AnalyzerOptions.AdditionalFiles,
        project.ParseOptions as CSharpParseOptions,
        project.AnalyzerOptions.AnalyzerConfigOptionsProvider);

    private static bool AreSame(GeneratorDriver before, GeneratorDriver after, CancellationToken cancellationToken)
    {
        var held = before.GetRunResult().GeneratedTrees;
        var made = after.GetRunResult().GeneratedTrees;

        return held.Length == made.Length && held.Zip(made).All(pair => string.Equals(pair.First.FilePath, pair.Second.FilePath, StringComparison.Ordinal) && pair.First.GetText(cancellationToken).ContentEquals(pair.Second.GetText(cancellationToken)));
    }
}
