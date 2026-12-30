using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.Impact;

internal sealed class SurfaceDeltas(IReadOnlyList<SurfaceDeltas.RootPair> pairs, bool shared)
{
    private const string Friends = "InternalsVisibleToAttribute";

    private static readonly SyntaxNode Nothing = SyntaxFactory.CompilationUnit();

    public static async Task<SurfaceDeltas> OfAsync(EditedProject project, IReadOnlyList<DocumentId> changed, bool generated, CancellationToken cancellationToken)
    {
        List<RootPair> pairs = [];

        foreach (var id in changed.Where(id => id.ProjectId == project.After.Id))
            pairs.Add(new(await RootAsync(project.Before.GetDocument(id), cancellationToken).ConfigureAwait(false), await RootAsync(project.After.GetDocument(id), cancellationToken).ConfigureAwait(false)));

        if (generated)
            pairs.AddRange(await GeneratedAsync(project, cancellationToken).ConfigureAwait(false));

        return new(pairs, await AreSharedAsync(project, cancellationToken).ConfigureAwait(false));
    }

    public SurfaceDelta Outside() => Compared(shared ? SurfaceReach.Friends : SurfaceReach.Dependents);

    public SurfaceDelta Inside() => Compared(SurfaceReach.Itself);

    private SurfaceDelta Compared(SurfaceReach reach)
    {
        var delta = new SurfaceDelta();

        foreach (var pair in pairs)
            delta.Merge(SurfaceComparison.Between(pair.Before, pair.After, reach));

        return delta;
    }

    private static async Task<IEnumerable<RootPair>> GeneratedAsync(EditedProject project, CancellationToken cancellationToken)
    {
        var (before, after) = await GeneratedSources.TreesAsync(project, cancellationToken).ConfigureAwait(false);
        var held = before.ToDictionary(static tree => tree.FilePath, static tree => tree.GetRoot(), StringComparer.Ordinal);
        var edited = after.ToDictionary(static tree => tree.FilePath, static tree => tree.GetRoot(), StringComparer.Ordinal);

        return held.Keys.Union(edited.Keys, StringComparer.Ordinal).Select(path => new RootPair(held.GetValueOrDefault(path, Nothing), edited.GetValueOrDefault(path, Nothing)));
    }

    private static async Task<SyntaxNode> RootAsync(Document? document, CancellationToken cancellationToken) =>
        document is null ? Nothing : await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) ?? Nothing;

    private static async Task<bool> AreSharedAsync(EditedProject project, CancellationToken cancellationToken) =>
        await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
        || compilation.Options.OutputKind is OutputKind.NetModule
        || compilation.Assembly.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name is Friends);

    internal readonly record struct RootPair(SyntaxNode Before, SyntaxNode After);
}
