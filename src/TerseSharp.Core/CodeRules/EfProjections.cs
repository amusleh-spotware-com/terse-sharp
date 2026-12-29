using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfProjections
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Reread),
    ];

    private static ImmutableArray<RuleHit> Reread(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [{ Expression: var test }, ..] } call || !EfOperators.Decides(access.Name.Identifier.ValueText))
            return [];

        if (BuiltBy(access.Expression) is not { } built || !ReadsMember(test))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfOperators.RunsInDatabase(call, context) && EfChains.RootOf(access.Expression, context) is not null && OwnTypeOf(built, context) is { } type
            ? [Hit(access.Name.Identifier.ValueText, type.Name)]
            : [];
    }

    private static RuleHit Hit(string step, string type) => new(
        step + " reads members of " + type + " after its constructor built it, which has no SQL translation",
        "call " + step + " on the entity before Select, or fill the row with an initializer: new " + type + " { ... }");

    private static BaseObjectCreationExpressionSyntax? BuiltBy(ExpressionSyntax source) =>
        ValueShapes.Bare(source) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" }, ArgumentList.Arguments: [{ Expression: var projection }] }
        && LambdaParts.From(projection)?.Body is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: > 0, Initializer: null } built
            ? built
            : null;

    private static bool ReadsMember(ExpressionSyntax test) =>
        LambdaParts.From(test) is { } parts && parts.Body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(access => parts.IsItem(access.Expression));

    private static ITypeSymbol? OwnTypeOf(BaseObjectCreationExpressionSyntax built, RuleContext context) =>
        context.TypeOf(built) is { } type && type.ContainingNamespace?.ToDisplayString().StartsWith("System", StringComparison.Ordinal) is not true ? type : null;
}
