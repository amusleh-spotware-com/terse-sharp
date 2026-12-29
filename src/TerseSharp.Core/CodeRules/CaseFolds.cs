using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record CaseFold(string Name, ExpressionSyntax Value, bool IsLetter);

internal sealed record FoldedPair(CaseFold Fold, ExpressionSyntax Left, ExpressionSyntax Right)
{
    public string Measured => "compares " + (Fold.IsLetter ? "char." : "") + Fold.Name + " results, which follow the current culture";
}

internal static class CaseFolds
{
    private static readonly FrozenSet<string> Comparing = FrozenSet.Create(
        StringComparer.Ordinal,
        nameof(string.Equals),
        nameof(string.Compare),
        nameof(string.CompareTo),
        nameof(string.Contains),
        nameof(string.StartsWith),
        nameof(string.EndsWith),
        nameof(string.IndexOf),
        nameof(string.LastIndexOf));

    public static FoldedPair? InCall(InvocationExpressionSyntax call, RuleContext context) =>
        Comparing.Contains(StringCalls.NameOf(call)) && StringCalls.Operands(call) is [var left, var right] && StringCalls.TakesOnlyText(call, context)
            ? Pair(left, right, context)
            : null;

    public static FoldedPair? Pair(ExpressionSyntax left, ExpressionSyntax right, RuleContext context) =>
        (Fold(left, context), Fold(right, context)) switch
        {
            ({ } first, { } second) when string.Equals(first.Name, second.Name, StringComparison.Ordinal) => new(first, first.Value, second.Value),
            ({ } first, null) when IsAlreadyFolded(right, first.Name, context) => new(first, first.Value, right),
            (null, { } second) when IsAlreadyFolded(left, second.Name, context) => new(second, left, second.Value),
            _ => null,
        };

    private static CaseFold? Fold(ExpressionSyntax expression, RuleContext context) => expression switch
    {
        ParenthesizedExpressionSyntax inner => Fold(inner.Expression, context),
        ConditionalAccessExpressionSyntax { WhenNotNull: InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax, ArgumentList.Arguments: [] } call } access =>
            Folded(call, new(StringCalls.NameOf(call), access.Expression, false), context),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [] } call =>
            Folded(call, new(StringCalls.NameOf(call), access.Expression, false), context),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax, ArgumentList.Arguments: [var letter] } call =>
            Folded(call, new(StringCalls.NameOf(call), letter.Expression, true), context),
        _ => null,
    };

    private static CaseFold? Folded(InvocationExpressionSyntax call, CaseFold fold, RuleContext context) =>
        fold.Name is nameof(string.ToLower) or nameof(string.ToUpper) && (context.Model is null || FollowsCulture(context.SymbolOf(call))) ? fold : null;

    private static bool FollowsCulture(ISymbol? symbol) => symbol is
        IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String, Parameters: [] }
        or IMethodSymbol { ContainingType.SpecialType: SpecialType.System_Char, Parameters: [_] };

    private static bool IsAlreadyFolded(ExpressionSyntax expression, string fold, RuleContext context) =>
        context.Model is null || (Text(context.ConstantOf(expression)) is { Length: > 0 } text && IsFolded(text, fold));

    private static string? Text(Optional<object?> constant) => constant.Value switch
    {
        string text => text,
        char letter => letter.ToString(),
        _ => null,
    };

    private static bool IsFolded(string text, string fold) =>
        fold is nameof(string.ToLower) ? !text.Any(char.IsUpper) : !text.Any(char.IsLower);
}
