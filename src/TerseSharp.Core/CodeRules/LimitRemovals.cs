using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LimitRemovals
{
    private const string Depth = "MaxDepth";

    private const string Filled = " removes the limit, so one caller can fill the memory or the disk";

    private static readonly FrozenSet<string> Limits = FrozenSet.Create(
        StringComparer.Ordinal,
        "MaxRequestBodySize", "MultipartBodyLengthLimit", "BufferBodyLengthLimit", "ValueLengthLimit", "MaximumReceiveMessageSize", Depth);

    private static readonly string[] Spaces = ["Microsoft.AspNetCore", "System.Text.Json", "Newtonsoft.Json"];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ResourceLimits, [SyntaxKind.SimpleAssignmentExpression, SyntaxKind.AttributeArgument], Set),
        new(PolicyRule.ResourceLimits, [SyntaxKind.Attribute], Marked),
    ];

    private static ImmutableArray<RuleHit> Set(SyntaxNode node, RuleContext context)
    {
        if (TargetOf(node) is not { } target || ValueOf(node) is not { } value || !Limits.Contains(CallSyntax.NameOf(target)))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsUnlimited(value, context) && IsFramework(context.SymbolOf(target)) ? [HitFor(CallSyntax.NameOf(target), value)] : [];
    }

    private static ExpressionSyntax? TargetOf(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax assigned => assigned.Left,
        AttributeArgumentSyntax { NameEquals.Name: { } name } => name,
        _ => null,
    };

    private static ExpressionSyntax? ValueOf(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax assigned => assigned.Right,
        AttributeArgumentSyntax given => given.Expression,
        _ => null,
    };

    private static bool IsUnlimited(ExpressionSyntax value, RuleContext context) =>
        value.IsKind(SyntaxKind.NullLiteralExpression) || context.ConstantOf(value).Value is int.MaxValue or long.MaxValue;

    private static bool IsFramework(ISymbol? limit) =>
        limit?.ContainingNamespace?.ToDisplayString() is { } space && Spaces.Any(start => space.StartsWith(start, StringComparison.Ordinal));

    private static RuleHit HitFor(string name, ExpressionSyntax value)
    {
        var set = name + " = " + RuleGuards.Shown(value);

        return name is Depth
            ? new(set + " removes the limit, so deeply nested JSON can overflow the stack", "leave MaxDepth out, which allows 64 levels, or set the depth you expect") { Advisory = true }
            : new(set + Filled, "set the largest size you expect, such as " + name + " = 100 * 1024 * 1024") { Advisory = true };
    }

    private static ImmutableArray<RuleHit> Marked(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax mark || mark.Name.GetLastToken().ValueText is not ("DisableRequestSizeLimit" or "RequestSizeLimit"))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsOpen(mark, context) && IsFramework(context.SymbolOf(mark))
            ? [new(RuleGuards.Shown(mark) + Filled, "[RequestSizeLimit(100 * 1024 * 1024)] with the largest size you expect") { Advisory = true }]
            : [];
    }

    private static bool IsOpen(AttributeSyntax mark, RuleContext context) =>
        mark.ArgumentList?.Arguments is not [var size, ..] || IsUnlimited(size.Expression, context);
}
