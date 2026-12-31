using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class OwnPlan
{
    private const int WholeShare = 4;

    public static async Task<ProjectImpact> OfAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        await new Rebindings([project], [project], changed, SurfaceReach.Itself).FollowAsync(delta, cancellationToken).ConfigureAwait(false);

        return new(project, delta.Everything || await IsWideAsync(project, changed, delta, cancellationToken).ConfigureAwait(false) ? null : await JudgedAsync(project, changed, delta, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<bool> IsWideAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken) =>
        await Interceptions.AreHeldAsync(project.Before, cancellationToken).ConfigureAwait(false)
        || (delta.Imported && await project.HoldsErrorsAsync(changed, cancellationToken).ConfigureAwait(false))
        || await SurfaceWidening.WidensAsync(delta, [project], cancellationToken).ConfigureAwait(false);

    private static async Task<JudgedTrees?> JudgedAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        if (await project.After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } after || await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before)
            return null;

        var reported = await SuppressedDiagnostics.CompilerAsync(project.Before, before, cancellationToken).ConfigureAwait(false);
        var edited = new JudgedTrees(await EditedProject.TreesAsync(project.Before, changed, cancellationToken).ConfigureAwait(false), await EditedProject.TreesAsync(project.After, changed, cancellationToken).ConfigureAwait(false));

        var pair = new BaselinePair(before, after, reported);

        if (ConfinedChange.Judged(pair, delta, edited, cancellationToken) is not { } judged || await ReachedAsync(project, changed, delta, cancellationToken).ConfigureAwait(false) is not { } reached)
            return null;

        SyntaxTree[] others = [.. reached.Except(judged.Before).Except(judged.After)];
        var trees = new JudgedTrees([.. judged.Before, .. others], [.. judged.After, .. others]);

        return MovesOthers(delta, pair, trees, cancellationToken) ? null : trees;
    }

    private static bool MovesOthers(SurfaceDelta delta, BaselinePair pair, JudgedTrees trees, CancellationToken cancellationToken)
    {
        var isRunElsewhere = delta.Members.Exists(IsRunElsewhere);

        return (delta.Declared || isRunElsewhere)
            && (WholeOnly.MayMove(pair.Before, trees.Before, cancellationToken) || WholeOnly.MayMove(pair.After, trees.After, cancellationToken))
            && (isRunElsewhere || !ConstructedApart.AreUntouched(delta, pair, trees, cancellationToken));
    }

    private static bool IsRunElsewhere(ChangedMember member) => ReadsItsField(member.Before) || ReadsItsField(member.After) || IsInitializedAnew(member);

    private static bool ReadsItsField(SyntaxNode? member) =>
        member is PropertyDeclarationSyntax && member.DescendantNodes().Any(static node => node.IsKind(SyntaxKind.FieldExpression));

    private static bool IsInitializedAnew(ChangedMember member) =>
        member is { Before: PropertyDeclarationSyntax { Initializer: { } held }, After: PropertyDeclarationSyntax { Initializer: { } edited } } && !SyntaxFactory.AreEquivalent(held, edited);

    private static async Task<SyntaxTree[]?> ReachedAsync(EditedProject project, IReadOnlyList<DocumentId> changed, SurfaceDelta delta, CancellationToken cancellationToken)
    {
        if (!delta.Declared)
            return [];

        var reached = await ReachedDocuments.OfAsync([project], delta, cancellationToken).ConfigureAwait(false);
        DocumentId[] documents = [.. reached.Documents(project.After.Id).Except(changed)];

        if (documents.Length * WholeShare > project.After.DocumentIds.Count)
            return null;

        return [.. await EditedProject.TreesAsync(project.After, documents, cancellationToken).ConfigureAwait(false), .. reached.Generated(project.After.Id)];
    }
}
