using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

internal static class NamedReferences
{
    private const string AttributeSuffix = "Attribute";

    private static readonly FrozenSet<string> Unwritten = FrozenSet.Create(
        StringComparer.Ordinal,
        "GetEnumerator", "MoveNext", "Current", "GetAsyncEnumerator", "MoveNextAsync", "Dispose", "DisposeAsync", "GetAwaiter", "GetResult", "IsCompleted", "Deconstruct", "Add", "Cast", "Slice",
        "Select", "SelectMany", "Where", "Join", "GroupJoin", "GroupBy", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending");

    public static async Task<IEnumerable<ReferencedSymbol>> FindAsync(WorkspaceIndexes indexes, Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (!IsWritten(symbol) || !solution.Projects.All(static project => project.Language is LanguageNames.CSharp))
            return await SymbolFinder.FindReferencesAsync(symbol, solution, cancellationToken).ConfigureAwait(false);

        var naming = await NamingAsync(indexes, solution, symbol, cancellationToken).ConfigureAwait(false);

        await InheritanceNames.ForUsesAsync(solution, symbol, naming, cancellationToken).ConfigureAwait(false);

        return await SymbolFinder.FindReferencesAsync(symbol, solution, naming, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsWritten(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol type => type.SpecialType is SpecialType.None,
        IFieldSymbol field => field.AssociatedSymbol is null,
        IEventSymbol => true,
        IPropertySymbol property => !property.IsIndexer && !Unwritten.Contains(Simple(property.Name)),
        IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation } method => !Unwritten.Contains(Simple(method.Name)) && !BuildsACollection(method),
        _ => false,
    };

    private static bool BuildsACollection(IMethodSymbol method) =>
        method is { IsStatic: true, Parameters: [.., { Type.Name: "ReadOnlySpan" }] };

    private static string Simple(string name) => name[(name.LastIndexOf('.') + 1)..];

    private static async Task<ImmutableHashSet<Document>> NamingAsync(WorkspaceIndexes indexes, Solution solution, ISymbol symbol, CancellationToken cancellationToken)
    {
        var projects = LinkedSymbols.Reached(solution, symbol);
        var documents = await indexes.Generated.ReadAsync(solution, projects, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(symbol, projects, documents, cancellationToken).ConfigureAwait(false);
        var wanted = new Naming(
            documents.Table.Named(names),
            symbol is INamedTypeSymbol { TypeKind: TypeKind.Class, IsSealed: false, IsStatic: false } ? documents.Table.Named("base") : WordSet.Empty,
            documents.Table.Named("partial"));

        return [.. projects.SelectMany(project => documents.Selected(project, wanted, static (file, naming) => naming.MayBeIn(file)))];
    }

    private static async Task<string[]> NamesAsync(ISymbol symbol, Project[] projects, NamedDocuments documents, CancellationToken cancellationToken)
    {
        var name = Simple(symbol.Name);

        if (symbol is not INamedTypeSymbol)
            return symbol is IPropertySymbol ? [name, "get_" + name, "set_" + name] : [name];

        HashSet<string> names = [with(StringComparer.Ordinal), name];

        foreach (var document in projects.SelectMany(project => documents.Aliasing(project, name)))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is CompilationUnitSyntax unit)
                names.UnionWith(unit.Usings.Where(static directive => directive is { Alias: not null, GlobalKeyword.RawKind: not 0 }).Select(static directive => directive.Alias?.Name.Identifier.ValueText).OfType<string>());
        }

        return [.. names.SelectMany(Spellings)];
    }

    private static string[] Spellings(string name) =>
        name.Length > AttributeSuffix.Length && name.EndsWith(AttributeSuffix, StringComparison.Ordinal) ? [name, name[..^AttributeSuffix.Length]] : [name];

    private readonly record struct Naming(WordSet Names, WordSet Bases, WordSet Parts)
    {
        public bool MayBeIn(FileWords file) => file.MayHold(Names) || (Bases.Meets(file.Ids) && Parts.Meets(file.Ids));
    }
}
