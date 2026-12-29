using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotMembers
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AotSafety, [SyntaxKind.SimpleMemberAccessExpression], Located),
        new(PolicyRule.AotSafety, [SyntaxKind.InvocationExpression], Compiled),
    ];

    private static ImmutableArray<RuleHit> Located(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Location" } access || !AotScope.Modes(context).LosesFiles)
            return [];

        if (AotScope.IsDeclared(access) || AotScope.Mentions(access, nameof(AppContext.BaseDirectory)))
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, "System.Reflection.Assembly")
            ? [new(RuleGuards.Shown(access) + " is empty in a single-file or native AOT app", "AppContext.BaseDirectory for the folder of the app, or Environment.ProcessPath for its file")]
            : [];
    }

    private static ImmutableArray<RuleHit> Compiled(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } call || CallSyntax.NameOf(call.Expression) is not "Compile")
            return [];

        if (!AotScope.Modes(context).Aot || AotScope.IsDeclared(call) || AsksTheRuntime(call))
            return [];

        return context.Model is null || RuleGuards.IsOrDerivesFrom(context.SymbolOf(call)?.ContainingType, "System.Linq.Expressions.LambdaExpression")
            ? [new(RuleGuards.Shown(call) + " is interpreted under native AOT, which is slow", "write the delegate in code, or make it with a source generator") { Advisory = true }]
            : [];
    }

    private static bool AsksTheRuntime(SyntaxNode call) =>
        AotScope.Mentions(call, "IsDynamicCodeSupported") || AotScope.Mentions(call, "IsDynamicCodeCompiled");
}
