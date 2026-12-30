using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal sealed class SurfaceWidening(EditedProject[] projects, CancellationToken cancellationToken)
{
    private const string Handler = "InterpolatedStringHandler";
    private const string Closed = "closed";

    public static async Task<bool> WidensAsync(SurfaceDelta delta, EditedProject[] projects, CancellationToken cancellationToken)
    {
        var widening = new SurfaceWidening(projects, cancellationToken);

        return await widening.AnyAsync(delta.Captures, widening.IsCapturedAsync).ConfigureAwait(false)
            || await widening.AnyAsync(delta.Created, widening.IsCreatedImplicitlyAsync).ConfigureAwait(false)
            || await widening.AnyAsync(delta.Arrivals, widening.IsClosedAsync).ConfigureAwait(false);
    }

    private async Task<bool> AnyAsync<TItem>(List<TItem> items, Func<TItem, Task<bool>> matches)
    {
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await matches(item).ConfigureAwait(false))
                return true;
        }

        return false;
    }

    private async Task<bool> IsCapturedAsync(HiddenName hidden)
    {
        if (hidden.Within is { } within)
            return SurfaceNames.Mentions(within, hidden.Name);

        var wanted = new WantedWords(TextWords.Hashed([hidden.Name]), Creations: false);

        return (await SearchedFile.RootsAsync(projects, wanted, cancellationToken).ConfigureAwait(false)).Exists(root => SurfaceNames.Mentions(root, hidden.Name));
    }

    private async Task<bool> IsCreatedImplicitlyAsync(TypeDeclarationSyntax type) =>
        await SymbolAsync(type).ConfigureAwait(false) is not { } symbol
        || symbol.AllInterfaces.Any(static implemented => implemented.SpecialType is SpecialType.System_Collections_IEnumerable)
        || symbol.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name.StartsWith(Handler, StringComparison.Ordinal) is true)
        || await IsDefaultMovedAsync(symbol).ConfigureAwait(false);

    private async Task<bool> IsDefaultMovedAsync(INamedTypeSymbol type)
    {
        var id = type.GetDocumentationCommentId() ?? string.Empty;

        foreach (var project in projects)
        {
            if (await IsDefaultAsync(project.Before, id).ConfigureAwait(false) != await IsDefaultAsync(project.After, id).ConfigureAwait(false))
                return true;
        }

        return false;
    }

    private async Task<bool?> IsDefaultAsync(Project project, string id) =>
        await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation && DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is INamedTypeSymbol type
            ? !type.IsAbstract && type.InstanceConstructors.Any(static constructor => constructor is { Parameters.IsEmpty: true, DeclaredAccessibility: Accessibility.Public })
            : null;

    private async Task<bool> IsClosedAsync(BaseTypeDeclarationSyntax type) =>
        type.BaseList is not null
        && (await SymbolAsync(type).ConfigureAwait(false) is not { } symbol || IsClosed(symbol.BaseType));

    private bool IsClosed(INamedTypeSymbol? type) =>
        type is { DeclaringSyntaxReferences: var declarations }
        && declarations.Any(reference => reference.GetSyntax(cancellationToken) is BaseTypeDeclarationSyntax { Modifiers: var modifiers } && modifiers.Any(static modifier => modifier.ValueText is Closed));

    private async Task<INamedTypeSymbol?> SymbolAsync(BaseTypeDeclarationSyntax type)
    {
        foreach (var project in projects.SelectMany(static project => new[] { project.After, project.Before }))
        {
            if (await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation && compilation.ContainsSyntaxTree(type.SyntaxTree))
                return compilation.GetSemanticModel(type.SyntaxTree).GetDeclaredSymbol(type, cancellationToken) as INamedTypeSymbol;
        }

        return null;
    }
}
