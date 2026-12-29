using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ClosedByDefaultRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ClosedByDefault, [SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration], Judge),
        .. HiddenCases.Rules,
        .. KindUnions.Rules,
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax type || !type.Modifiers.Any(SyntaxKind.AbstractKeyword))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return context.DeclaredBy(type) is INamedTypeSymbol symbol && CanClose(symbol, context) && context.CompilesOrSkips(PolicyRule.ClosedByDefault, LanguageFeature.ClosedType)
            ? [Hit(type, [.. Derivations.ChildrenOf(symbol, context)], context)]
            : [];
    }

    public static bool CanClose(INamedTypeSymbol symbol, RuleContext context) =>
        !IsLeftOpen(symbol, context) && Derivations.ChildrenOf(symbol, context).All(FitsClosed);

    private static bool IsLeftOpen(INamedTypeSymbol symbol, RuleContext context) =>
        TypeFacts.IsListed(symbol, context.Settings(PolicyRule.ClosedByDefault, "openTypes"))
        || IsDerivedOutside(symbol, context)
        || IsPackedApi(symbol, context);

    private static bool IsDerivedOutside(INamedTypeSymbol symbol, RuleContext context) =>
        Derivations.IsExtendedElsewhere(symbol, context) || RuntimeDerivations.IsMocked(symbol, context);

    private static bool IsPackedApi(INamedTypeSymbol symbol, RuleContext context) =>
        TypeFacts.IsVisibleOutside(symbol) && PackedProjects.Packs(context.Project);

    private static bool FitsClosed(INamedTypeSymbol derived) =>
        derived.TypeParameters.All(parameter => derived.BaseType?.TypeArguments.Contains(parameter, SymbolEqualityComparer.Default) is true);

    private static RuleHit Hit(TypeDeclarationSyntax type, INamedTypeSymbol[] cases, RuleContext context) => new(
        "abstract " + TypeFacts.Word(type) + " " + type.Identifier.ValueText + " does not tell the compiler its cases, so no switch over it is exhaustive",
        "write " + TypeFacts.Header(type, "closed") + CaseAdvice(cases, context));

    private static string CaseAdvice(INamedTypeSymbol[] cases, RuleContext context)
    {
        if (cases.Length is 0)
            return ", with sealed or closed on every case";

        string[] open = [.. cases.Where(derived => IsOpen(derived, context)).Select(static derived => derived.Name).Order(StringComparer.Ordinal)];

        return open.Length is 0 ? "" : ", with sealed or closed on " + string.Join(", ", open);
    }

    private static bool IsOpen(INamedTypeSymbol derived, RuleContext context) =>
        derived is { IsSealed: false, IsClosed: false } && (derived.IsAbstract || !Derivations.IsExtended(derived, context));
}
