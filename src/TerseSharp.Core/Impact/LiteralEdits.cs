using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class LiteralEdits
{
    public static async Task<bool> AreInertAsync(EditedProject[] projects, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        foreach (var project in projects)
        {
            foreach (var id in changed.Where(id => id.ProjectId == project.After.Id))
            {
                if (!await IsInertAsync(project.Before.GetDocument(id), project.After.GetDocument(id), cancellationToken).ConfigureAwait(false))
                    return false;
            }
        }

        return true;
    }

    public static async Task<bool> AreUnobservedAsync(EditedProject[] dependents, CancellationToken cancellationToken)
    {
        foreach (var project in dependents)
        {
            if (await GeneratedSources.GeneratesAsync(project.After, cancellationToken).ConfigureAwait(false) && !await GeneratedSources.AreSameAsync(project, cancellationToken).ConfigureAwait(false))
                return false;
        }

        return true;
    }

    private static async Task<bool> IsInertAsync(Document? before, Document? after, CancellationToken cancellationToken)
    {
        if (before is null || after is null)
            return false;

        var old = await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var edited = await after.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return old is not null
            && edited is not null
            && EditGate.BodyOnly(AttributeLiterals.Masked(old), AttributeLiterals.Masked(edited))
            && await AreInertAsync(after, AttributeLiterals.Changed(old, edited), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> AreInertAsync(Document after, AttributeSyntax[] changed, CancellationToken cancellationToken) =>
        await after.ModelAsync(cancellationToken).ConfigureAwait(false) is { } model
        && Array.TrueForAll(changed, attribute => AttributeLiterals.Inert(model.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType));
}
