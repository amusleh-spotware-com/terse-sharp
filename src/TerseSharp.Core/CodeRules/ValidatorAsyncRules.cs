using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ValidatorAsyncRules
{
    public const string Library = "FluentValidation";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Blocked)];

    private static ImmutableArray<RuleHit> Blocked(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var checkedValue], Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Validate" or "ValidateAndThrow" } access } call)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (!LibraryNames.IsIn(context.SymbolOf(call), Library) || LibraryNames.IsIn(context.TypeOf(checkedValue.Expression), Library))
            return [];

        var validator = context.TypeOf(access.Expression);

        return AsyncRuleOf(validator, context) is { } rule
            ? [new(validator?.Name + " has an async rule (" + rule + "), so " + access.Name + " throws", AsyncScope.AwaitFix(call, RuleGuards.Shown(access) + "Async(" + RuleGuards.Shown(checkedValue) + ")", context))]
            : [];
    }

    private static string? AsyncRuleOf(ITypeSymbol? validator, RuleContext context) => RuleGuards.IsOrDerivesFrom(validator, "FluentValidation.AbstractValidator`1")
        ? validator?.DeclaringSyntaxReferences
            .SelectMany(declared => declared.GetSyntax(context.Token).DescendantNodes())
            .OfType<InvocationExpressionSyntax>()
            .Where(static rule => !IsConditional(rule))
            .Select(static rule => CallSyntax.NameOf(rule.Expression))
            .FirstOrDefault(static name => name is "MustAsync" or "CustomAsync" or "WhenAsync" or "UnlessAsync")
        : null;

    private static bool IsConditional(InvocationExpressionSyntax rule) =>
        rule.Ancestors().Any(static outer => outer is IfStatementSyntax || IsConditionalBlock(outer));

    private static bool IsConditionalBlock(SyntaxNode node) =>
        node is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax block } && CallSyntax.NameOf(block.Expression) is "RuleSet" or "When" or "Unless";
}
