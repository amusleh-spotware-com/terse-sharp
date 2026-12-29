using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MisreadCalls
{
    private const string PathType = "System.IO.Path";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.InvocationExpression], Rooted),
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.InvocationExpression], SortedAgain),
    ];

    private static ImmutableArray<RuleHit> Rooted(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || ValueShapes.CalledName(call) is not "Combine")
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, PathType))
            return [];

        var fix = context.Resolves(PathType, "Join") ? "remove the leading separator, or join with Path.Join" : "remove the leading separator";

        return
        [
            .. call.ArgumentList.Arguments
                .Skip(1)
                .Where(argument => StartOf(argument.Expression, context) is ['/' or '\\', ..])
                .Select(argument => new RuleHit("Path.Combine drops everything before " + RuleGuards.Shown(argument) + ", which starts with a separator", fix) { At = argument }),
        ];
    }

    private static string? StartOf(ExpressionSyntax part, RuleContext context)
    {
        if (context.Model is null)
            return "/";

        if (context.ConstantOf(part) is { HasValue: true, Value: string text })
            return text;

        return part is InterpolatedStringExpressionSyntax { Contents: [InterpolatedStringTextSyntax first, ..] } ? first.TextToken.ValueText : null;
    }

    private static ImmutableArray<RuleHit> SortedAgain(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax earlier } access } call)
            return [];

        var second = ValueShapes.NameOf(access);
        var first = ValueShapes.CalledName(earlier);

        if (ThenOf(second) is not { } then || !IsSort(first))
            return [];

        if (context.Model is not null && (!IsLinq(context.SymbolOf(call)) || !IsLinq(context.SymbolOf(earlier))))
            return [];

        return [new(second + " sorts again after " + first + ", so the first order only breaks ties", then + RuleGuards.Shown(call.ArgumentList) + " in place of " + second) { At = access.Name }];
    }

    private static string? ThenOf(string sort) => sort switch
    {
        "OrderBy" => "ThenBy",
        "OrderByDescending" => "ThenByDescending",
        _ => null,
    };

    private static bool IsSort(string name) => ThenOf(name) is not null || name is "ThenBy" or "ThenByDescending";

    private static bool IsLinq(ISymbol? symbol) => symbol is IMethodSymbol && symbol.ContainingNamespace.ToDisplayString() is "System.Linq";
}
