using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core.Impact;

internal static class GeneratedSources
{
    private static readonly ConditionalWeakTable<IReadOnlyList<AnalyzerReference>, StrongBox<bool>> UnpromptedByReferences = [];
    private static readonly ConditionalWeakTable<SyntaxTree, StrongBox<TextWords>> Words = [];
    private static readonly WantedWords Prompts = new(TextWords.Hashed(GeneratorPrompt.Words), Creations: false);

    public static async Task<bool> MayChangeAsync(EditedProject project, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        if (IsUnprompted(project.After) || (await project.Before.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false)).Any())
            return true;

        foreach (var id in changed.Where(id => id.ProjectId == project.After.Id))
        {
            if (project.After.GetDocument(id) is not { } document || Prompts.Wants(TextWords.From(await document.GetTextAsync(cancellationToken).ConfigureAwait(false))))
                return true;
        }

        return false;
    }

    public static async Task<bool> GeneratesAsync(Project project, CancellationToken cancellationToken) =>
        IsUnprompted(project) || await IsPromptedAsync(project, cancellationToken).ConfigureAwait(false);

    public static async Task<bool> IsPromptedAsync(Project project, CancellationToken cancellationToken) =>
        await ImpactWords.Of(project.Solution).NamingAsync(project, Prompts, cancellationToken).ConfigureAwait(false) is not [];

    public static async Task<bool> AreSameAsync(EditedProject project, CancellationToken cancellationToken)
    {
        var trees = await TreesAsync(project, cancellationToken).ConfigureAwait(false);

        if (trees.Before.Length != trees.After.Length)
            return false;

        var held = trees.Before.ToLookup(static tree => tree.FilePath, StringComparer.Ordinal);

        return Array.TrueForAll(trees.After, tree => held[tree.FilePath].Any(known => IsSame(known, tree, cancellationToken)));
    }

    private static bool IsSame(SyntaxTree held, SyntaxTree tree, CancellationToken cancellationToken) =>
        held == tree || held.GetText(cancellationToken).ContentEquals(tree.GetText(cancellationToken));

    public static async Task<JudgedTrees> TreesAsync(EditedProject project, CancellationToken cancellationToken) => new(
        await TreesAsync(project.Before, cancellationToken).ConfigureAwait(false),
        await TreesAsync(project.After, cancellationToken).ConfigureAwait(false));

    public static async Task<SyntaxTree[]> TreesAsync(Project project, CancellationToken cancellationToken)
    {
        List<SyntaxTree> trees = [];

        foreach (var document in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree)
                trees.Add(tree);
        }

        return [.. trees];
    }

    public static async Task<SyntaxTree[]> CompiledAsync(Project project, CancellationToken cancellationToken)
    {
        var trees = await TreesAsync(project, cancellationToken).ConfigureAwait(false);

        return await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation && !Array.TrueForAll(trees, compilation.ContainsSyntaxTree)
            ? [.. compilation.SyntaxTrees.IntersectBy(trees.Select(static tree => tree.FilePath), static tree => tree.FilePath, StringComparer.Ordinal)]
            : trees;
    }

    public static async Task<SyntaxTree[]> NamingAsync(Project project, WantedWords wanted, CancellationToken cancellationToken) =>
        Array.FindAll(await CompiledAsync(project, cancellationToken).ConfigureAwait(false), tree => wanted.Wants(Words.GetValue(tree, static held => new(TextWords.From(held.GetText()))).Value));

    private static bool IsUnprompted(Project project) =>
        UnpromptedByReferences.GetValue(project.AnalyzerReferences, _ => new(project.AnalyzerReferences.Any(reference => !GeneratorPrompt.Awaited(project, reference) && !reference.GetGenerators(LanguageNames.CSharp).IsEmpty))).Value;
}
