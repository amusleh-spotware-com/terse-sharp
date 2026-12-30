using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct InactiveReach(string[] Names, Project[] Projects)
{
    private const string AttributeSuffix = "Attribute";

    public static InactiveReach Of(Solution solution, ISymbol symbol, string? half)
    {
        var confined = symbol is { DeclaredAccessibility: Accessibility.Private, ContainingType: { } owner } && !IsPartial(owner);
        var declaring = confined ? DeclaredBy(solution, symbol.ContainingType) : null;
        var projects = declaring is null ? Searched(solution, symbol) : Owners(solution, declaring);
        var kept = half is { Length: > 0 }
            ? Array.FindAll(projects, project => string.Equals(TestScope.Of(project), half, StringComparison.Ordinal))
            : projects;

        return new(NamesOf(symbol), kept) { Declaring = declaring, Shapes = NamelessShape.Declared(symbol), Unwritten = UnwrittenSymbols.Declared(symbol) };
    }

    public static InactiveReach Of(SolutionChange change, DeclaredShape[] altered)
    {
        var confined = Array.TrueForAll(altered, static name => name.Confined);
        var projects = confined
            ? Owners(change.After, change.Changed)
            : [.. change.Changed.Select(static id => id.ProjectId)
                .Concat(EditGate.Dependents(change.After, change.Changed))
                .Distinct()
                .Select(change.After.GetProject)
                .OfType<Project>()];

        var names = altered.Select(static declared => declared.Name).Where(static name => !NamelessUses.IsNameless(name));

        return new([.. names.SelectMany(Spellings).Distinct(StringComparer.Ordinal)], projects)
        {
            Declaring = confined ? [.. change.Changed] : null,
            Shapes = [.. altered.Select(static declared => declared.Nameless).OfType<NamelessShape>().Distinct()],
            Unwritten = [.. altered.Select(static declared => declared.Unwritten).OfType<string>().Distinct(StringComparer.Ordinal)],
        };
    }

    public bool Partial { get; init; }

    public DocumentId[]? Declaring { get; init; }

    public bool Confined => Declaring is not null;

    public string? Under { get; init; }

    public NamelessShape[] Shapes { get; init; } = [];

    public string[] Unwritten { get; init; } = [];

    public bool IsEmpty => Names is [] && Shapes is [] && Unwritten is [];

    public bool Holds(InactiveName name) => NamelessUses.IsNameless(name.Name)
        ? Array.Exists(Shapes, shape => shape.Fits(name))
        : HoldsName(name.Name);

    public WordSet? Wanted(WordTable table) => (Shapes, Partial) switch
    {
        (not [], _) => null,
        (_, true) when Array.Exists(Names, static name => name.Length is 0) => null,
        (_, true) => table.Containing(Names),
        _ => table.Named(Names),
    };

    public bool Reaches(Document document) => document is { FilePath.Length: > 0, Project.Language: LanguageNames.CSharp }
        && document.FilePath.AsSpan().StartsWith(Under, PathBoundary.Comparison)
        && (Declaring is null || Array.IndexOf(Declaring, document.Id) >= 0);

    private bool HoldsName(string written) => Partial
        ? Array.Exists(Names, part => written.Contains(part, StringComparison.OrdinalIgnoreCase))
        : Array.IndexOf(Names, written) >= 0;

    private static bool IsPartial(ISymbol owner) => owner.DeclaringSyntaxReferences
        .Select(static reference => reference.GetSyntax())
        .OfType<TypeDeclarationSyntax>()
        .Any(static declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static DocumentId[] DeclaredBy(Solution solution, ISymbol owner) =>
        [.. owner.DeclaringSyntaxReferences.SelectMany(reference => solution.GetDocumentIdsWithFilePath(reference.SyntaxTree.FilePath))];

    private static Project[] Owners(Solution solution, IReadOnlyList<DocumentId> documents) =>
        [.. documents.Select(static id => id.ProjectId).Distinct().Select(solution.GetProject).OfType<Project>()];

    private static Project[] Searched(Solution solution, ISymbol symbol) =>
        LinkedSymbols.Dependents(solution, symbol) is { Length: > 0 } dependents ? dependents : [.. solution.Projects];

    private static string[] NamesOf(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor } => [symbol.ContainingType.Name],
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } or IPropertySymbol { IsIndexer: true } => [],
        _ => Spellings(symbol.Name[(symbol.Name.LastIndexOf('.') + 1)..]),
    };

    private static string[] Spellings(string name) =>
        name.Length > AttributeSuffix.Length && name.EndsWith(AttributeSuffix, StringComparison.Ordinal)
            ? [name, name[..^AttributeSuffix.Length]]
            : [name];
}
