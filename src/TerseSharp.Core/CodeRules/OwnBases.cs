using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OwnBases
{
    private const int ShownMembers = 4;

    public static bool IsOwn(INamedTypeSymbol type, RuleContext context) => type.DeclaringSyntaxReferences is [_, ..] parts
        ? parts.Any(static part => !IsGenerated(part.SyntaxTree.FilePath))
        : context.Project?.Solution.Projects.Any(project => project.AssemblyName == type.ContainingAssembly?.Name) is true;

    public static ImmutableArray<RuleHit> Judged(TypeDeclarationSyntax type, INamedTypeSymbol parent, RuleContext context)
    {
        var opening = type.Identifier.ValueText + " derives from ";

        return parent switch
        {
            { IsAbstract: false } => [new(opening + "the concrete " + TypeFacts.Word(parent) + " " + parent.Name, (Grounded(parent, context) ?? Held(type, parent, context)) + InheritedAttributes.Repeated(parent))],
            _ when BaseShape.IsContract(parent) => [new(opening + parent.Name + ", which has only abstract members", "make " + parent.Name + " an interface and implement it")],
            _ when BaseShape.IsData(parent) => Closing(opening, parent, context),
            _ => [new(opening + parent.Name + ", an abstract " + TypeFacts.Word(parent) + " with state or behaviour", (Grounded(parent, context) ?? Passed(parent)) + InheritedAttributes.Repeated(parent))],
        };
    }

    private static bool IsGenerated(string path) =>
        GeneratedCode.IsGeneratedName(path) || path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("\\obj\\", StringComparison.Ordinal);

    private static ImmutableArray<RuleHit> Closing(string opening, INamedTypeSymbol parent, RuleContext context) =>
        parent.ContainingAssembly.Name == context.Model?.Compilation.AssemblyName && context.Compiles(LanguageFeature.ClosedType) && ClosedByDefaultRule.CanClose(parent, context)
            ? [new(opening + parent.Name + ", an open abstract " + TypeFacts.Word(parent) + " that only carries data", "write closed " + TypeFacts.Word(parent) + " " + parent.Name + " with each case sealed, or a union")]
            : [];

    private static string? Grounded(INamedTypeSymbol parent, RuleContext context) =>
        parent.BaseType is { SpecialType: SpecialType.None } framework && !IsOwn(framework.OriginalDefinition, context)
            ? "derive from " + framework.Name + " directly and take what " + parent.Name + " adds as a constructor parameter"
            : null;

    private static string Held(TypeDeclarationSyntax type, INamedTypeSymbol parent, RuleContext context)
    {
        var used = Used(type, parent, context);

        return "take " + parent.Name + " as a constructor parameter, keep it in a private readonly field and forward "
            + (used.Length is 0 ? "the members you use" : string.Join(", ", used))
            + "; give both an interface when callers take " + parent.Name;
    }

    private static string Passed(INamedTypeSymbol parent)
    {
        string[] steps = [.. parent.GetMembers().Where(static member => member is { IsAbstract: true, IsImplicitlyDeclared: false } and not IMethodSymbol { AssociatedSymbol: not null }).Select(static member => member.Name).Distinct(StringComparer.Ordinal).Take(ShownMembers)];

        return "make " + parent.Name + " sealed and pass "
            + (steps.Length is 0 ? "what varies" : string.Join(", ", steps))
            + " in as an interface or a delegate; add an interface when callers take " + parent.Name;
    }

    private static string[] Used(TypeDeclarationSyntax type, INamedTypeSymbol parent, RuleContext context) =>
    [
        .. type.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Select(context.SymbolOf)
            .OfType<ISymbol>()
            .Where(symbol => symbol is { IsStatic: false } and not INamedTypeSymbol && SymbolEqualityComparer.Default.Equals(symbol.ContainingType?.OriginalDefinition, parent))
            .Select(static symbol => symbol.Name)
            .Distinct(StringComparer.Ordinal)
            .Take(ShownMembers),
    ];
}
