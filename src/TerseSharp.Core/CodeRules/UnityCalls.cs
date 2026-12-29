using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityCalls
{
    private static readonly FrozenSet<string> OneFrame = FrozenSet.Create(
        StringComparer.Ordinal,
        "GetKeyDown",
        "GetKeyUp",
        "GetButtonDown",
        "GetButtonUp",
        "GetMouseButtonDown",
        "GetMouseButtonUp");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.InvocationExpression], MissedInput),
        new(PolicyRule.Unity, [SyntaxKind.InvocationExpression], WrongCoroutine),
    ];

    private static ImmutableArray<RuleHit> MissedInput(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax read } call || !OneFrame.Contains(read.Name.Identifier.ValueText) || !IsInFixedUpdate(call))
            return [];

        return context.Model is null || (UnityTypes.IsMemberOf(context.SymbolOf(call), "UnityEngine.Input") && UnityTypes.IsBehaviour(UnityTypes.Owner(call, context)))
            ? [new(RuleGuards.Shown(read) + " in FixedUpdate misses input, it is true for one frame only", "read " + RuleGuards.Shown(call) + " in Update, keep it in a field and use the field here")]
            : [];
    }

    private static bool IsInFixedUpdate(SyntaxNode call) =>
        AsyncScope.FunctionOf(call) is MethodDeclarationSyntax { Identifier.ValueText: "FixedUpdate", ParameterList.Parameters.Count: 0 };

    private static ImmutableArray<RuleHit> WrongCoroutine(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax made }] } call || CallSyntax.NameOf(call.Expression) is not "StopCoroutine")
            return [];

        return context.Model is null || (UnityTypes.IsMemberOf(context.SymbolOf(call), UnityTypes.Behaviour) && IsIterator(context.SymbolOf(made), context))
            ? [new(RuleGuards.Shown(call) + " stops a new " + CallSyntax.NameOf(made.Expression) + ", not the one that runs", "keep the Coroutine that StartCoroutine(" + RuleGuards.Shown(made) + ") returns in a field and pass that field")]
            : [];
    }

    private static bool IsIterator(ISymbol? method, RuleContext context) =>
        method is IMethodSymbol { DeclaringSyntaxReferences: [var declared, ..] }
        && declared.GetSyntax(context.Token).DescendantNodes().Any(static step => step is YieldStatementSyntax);
}
