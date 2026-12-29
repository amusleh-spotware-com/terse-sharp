using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorPipelines
{
    private const string ByAttribute = "context.SyntaxProvider.ForAttributeWithMetadataName(\"Namespace.NameAttribute\", predicate, transform)";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SourceGenerator, [SyntaxKind.InvocationExpression], Combined),
        new(PolicyRule.SourceGenerator, [SyntaxKind.InvocationExpression], Searched),
    ];

    private static ImmutableArray<RuleHit> Combined(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Combine" } access, ArgumentList.Arguments: [{ Expression: var other }, ..] })
            return [];

        if (!GeneratorApi.IsInside(node, context))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        ExpressionSyntax[] sides = [access.Expression, other];

        return Array.Find(sides, side => GeneratorApi.HoldsCompilation(context.TypeOf(side))) is { } whole
            ? [new("combines with the whole compilation, so every edit runs this step again for every item", RuleGuards.Shown(whole) + ".Select((compilation, _) => compilation.AssemblyName), with the values you need, then Combine")]
            : [];
    }

    private static ImmutableArray<RuleHit> Searched(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var predicate }, { Expression: var transform }] } call || CallSyntax.NameOf(call.Expression) is not "CreateSyntaxProvider")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!context.Resolves("Microsoft.CodeAnalysis.SyntaxValueProvider", "ForAttributeWithMetadataName"))
            return [];

        if (FunctionOf(predicate, context) is { } test && LooksForAttribute(test))
            return [new("looks for an attribute in every file with CreateSyntaxProvider", ByAttribute) { Advisory = true }];

        return FunctionOf(transform, context) is { } read && WalksBases(read)
            ? [new("walks the base types or interfaces of every type again on every edit", "mark the types with an attribute and use " + ByAttribute) { Advisory = true }]
            : [];
    }

    private static SyntaxNode? FunctionOf(ExpressionSyntax given, RuleContext context) => given is AnonymousFunctionExpressionSyntax
        ? given
        : context.SymbolOf(given) is IMethodSymbol { DeclaringSyntaxReferences: [var declared, ..] } ? declared.GetSyntax(context.Token) : null;

    private static bool LooksForAttribute(SyntaxNode predicate) =>
        predicate.DescendantNodes().Any(static node => node is IdentifierNameSyntax { Identifier.ValueText: "AttributeLists" or "AttributeSyntax" })
        && !predicate.DescendantNodes().Any(static node => node is ConstantPatternSyntax { Expression: LiteralExpressionSyntax { Token.ValueText: "0" } } || node.IsKind(SyntaxKind.EqualsExpression));

    private static bool WalksBases(SyntaxNode transform) => transform.DescendantNodes().Any(static node => node switch
    {
        IdentifierNameSyntax { Identifier.ValueText: "AllInterfaces" } => true,
        AssignmentExpressionSyntax { Right: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "BaseType" } } => true,
        _ => false,
    });
}
