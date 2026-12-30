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
        var words = await indexes.Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        var projects = LinkedSymbols.Dependents(solution, symbol) is { Length: > 0 } dependents ? dependents : [.. solution.Projects];
        var generated = await GeneratedAsync(indexes, projects, words, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(symbol, projects, words, cancellationToken).ConfigureAwait(false);
        var wanted = words.Table.Named(names);
        var based = symbol is INamedTypeSymbol { TypeKind: TypeKind.Class, IsSealed: false, IsStatic: false } ? words.Table.Named("base") : WordSet.Empty;
        var parts = words.Table.Named("partial");

        return
        [
            .. projects.SelectMany(project => words.Selected(project.Id, (wanted, based, parts), static (file, sets) => file.MayHold(sets.wanted) || (sets.based.Meets(file.Ids) && sets.parts.Meets(file.Ids)))
                .Select(project.GetDocument)
                .OfType<Document>()),
            .. generated.Where(entry => entry.Words.MayHold(wanted)).Select(static entry => entry.Document),
        ];
    }

    private static async Task<string[]> NamesAsync(ISymbol symbol, Project[] projects, SolutionWords words, CancellationToken cancellationToken)
    {
        var name = Simple(symbol.Name);

        if (symbol is not INamedTypeSymbol)
            return [name];

        HashSet<string> names = [with(StringComparer.Ordinal), name];

        foreach (var document in projects.SelectMany(project => words.Aliasing(project.Id, name).Select(project.GetDocument)).OfType<Document>())
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is CompilationUnitSyntax unit)
                names.UnionWith(unit.Usings.Where(static directive => directive is { Alias: not null, GlobalKeyword.RawKind: not 0 }).Select(static directive => directive.Alias?.Name.Identifier.ValueText).OfType<string>());
        }

        return [.. names.SelectMany(Spellings)];
    }

    private static string[] Spellings(string name) =>
        name.Length > AttributeSuffix.Length && name.EndsWith(AttributeSuffix, StringComparison.Ordinal) ? [name, name[..^AttributeSuffix.Length]] : [name];

    private static async Task<GeneratedWords[]> GeneratedAsync(WorkspaceIndexes indexes, Project[] projects, SolutionWords words, CancellationToken cancellationToken)
    {
        var prompts = words.Table.Named(GeneratorPrompt.Words);
        var found = new GeneratedWords[projects.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = await indexes.Names.GeneratesAsync(projects[index], words.Holding(projects[index].Id, prompts), token).ConfigureAwait(false)
                ? await indexes.Words.GeneratedAsync(projects[index], token).ConfigureAwait(false)
                : []).ConfigureAwait(false);

        return [.. found.SelectMany(static entries => entries)];
    }
}
