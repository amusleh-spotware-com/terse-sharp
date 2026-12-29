using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetAddresses
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.SimpleAssignmentExpression], Based)];

    private static ImmutableArray<RuleHit> Based(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var address] } } assignment || CallSyntax.NameOf(assignment.Left) is not "BaseAddress")
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return IsOfClient(assignment.Left, context) && CutAddress(address.Expression, context) is { } text && !IsRequestedWhole(node)
            ? [new("a relative address replaces the last part of " + text + ", because it has no slash at the end", "new Uri(\"" + text + "/\")") { Advisory = true }]
            : [];
    }

    private static bool IsOfClient(ExpressionSyntax target, RuleContext context) =>
        context.SymbolOf(target) is IPropertySymbol property && RuleGuards.IsNamed(property.ContainingType, "System.Net.Http.HttpClient");

    private static string? CutAddress(ExpressionSyntax address, RuleContext context) =>
        context.ConstantOf(address).Value is string text && LosesItsEnd(text) ? text : null;

    private static bool LosesItsEnd(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address)
        && address is { Scheme: "http" or "https", AbsolutePath: not "/", Query: "", Fragment: "" }
        && !address.AbsolutePath.EndsWith('/');

    private static bool IsRequestedWhole(SyntaxNode node) => node.SyntaxTree
        .GetRoot()
        .DescendantNodes()
        .Any(static found => found is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var first }, ..] } call
            && CallSyntax.NameOf(call.Expression).EndsWith("Async", StringComparison.Ordinal)
            && IsNothing(first));

    private static bool IsNothing(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.NullLiteralExpression) || literal.Token.ValueText is "",
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText is "Empty",
        _ => false,
    };
}
