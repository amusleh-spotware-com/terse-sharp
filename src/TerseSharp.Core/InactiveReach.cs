using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct InactiveReach(string[] Names, IEnumerable<Document> Documents)
{
    private const string AttributeSuffix = "Attribute";

    public static InactiveReach Of(Solution solution, ISymbol symbol, string? half)
    {
        var confined = symbol is { DeclaredAccessibility: Accessibility.Private, ContainingType: { } owner } && !IsPartial(owner);
        var documents = confined
            ? Declaring(solution, symbol.ContainingType)
            : Searched(solution, symbol).SelectMany(static project => project.Documents);
        var kept = half is { Length: > 0 }
            ? documents.Where(document => string.Equals(TestScope.Of(document.Project), half, StringComparison.Ordinal))
            : documents;

        return new(NamesOf(symbol), kept) { Confined = confined, Shapes = NamelessShape.Declared(symbol), Unwritten = UnwrittenSymbols.Declared(symbol) };
    }

    public static InactiveReach Of(SolutionChange change, DeclaredShape[] altered)
    {
        var confined = Array.TrueForAll(altered, static name => name.Confined);
        var documents = confined
            ? change.Changed.Select(change.After.GetDocument).OfType<Document>()
            : change.Changed.Select(static id => id.ProjectId)
                .Concat(EditGate.Dependents(change.After, change.Changed))
                .Distinct()
                .SelectMany(id => change.After.GetProject(id)?.Documents ?? []);

        var names = altered.Select(static declared => declared.Name).Where(static name => !NamelessUses.IsNameless(name));

        return new([.. names.SelectMany(Spellings).Distinct(StringComparer.Ordinal)], documents)
        {
            Confined = confined,
            Shapes = [.. altered.Select(static declared => declared.Nameless).OfType<NamelessShape>().Distinct()],
            Unwritten = [.. altered.Select(static declared => declared.Unwritten).OfType<string>().Distinct(StringComparer.Ordinal)],
        };
    }

    public bool Partial { get; init; }

    public bool Confined { get; init; }

    public string? Under { get; init; }

    public NamelessShape[] Shapes { get; init; } = [];

    public string[] Unwritten { get; init; } = [];

    public bool IsEmpty => Names is [] && Shapes is [] && Unwritten is [];

    public bool Holds(InactiveName name) => NamelessUses.IsNameless(name.Name)
        ? Array.Exists(Shapes, shape => shape.Fits(name))
        : HoldsName(name.Name);

    public bool MayHold(string text) =>
        Shapes is not [] || Array.Exists(Names, name => text.Contains(name, StringComparison.OrdinalIgnoreCase));

    private bool HoldsName(string written) => Partial
        ? Array.Exists(Names, part => written.Contains(part, StringComparison.OrdinalIgnoreCase))
        : Array.IndexOf(Names, written) >= 0;

    private static bool IsPartial(ISymbol owner) => owner.DeclaringSyntaxReferences
        .Select(static reference => reference.GetSyntax())
        .OfType<TypeDeclarationSyntax>()
        .Any(static declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static IEnumerable<Document> Declaring(Solution solution, ISymbol owner) => owner.DeclaringSyntaxReferences
        .SelectMany(reference => solution.GetDocumentIdsWithFilePath(reference.SyntaxTree.FilePath))
        .Select(solution.GetDocument)
        .OfType<Document>();

    private static IEnumerable<Project> Searched(Solution solution, ISymbol symbol) =>
        LinkedSymbols.Dependents(solution, symbol) is { Length: > 0 } dependents ? dependents : solution.Projects;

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
