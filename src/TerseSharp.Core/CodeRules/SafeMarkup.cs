using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SafeMarkup
{
    private const int LocalHops = 2;

    public static bool IsSafe(ExpressionSyntax value, RuleContext context) => IsSafe(value, context, LocalHops);

    public static bool IsSafePart(ExpressionSyntax part, RuleContext context, int hops) =>
        context.TypeOf(part) is { IsValueType: true } || IsSafe(part, context, hops);

    private static bool IsSafe(ExpressionSyntax value, RuleContext context, int hops)
    {
        if (context.ConstantOf(value).HasValue)
            return true;

        return PartsOf(value) is [_, ..] parts
            ? parts.All(part => IsSafePart(part, context, hops))
            : HasSafeOrigin(value, context) || (hops > 0 && MarkupSources.AreSafe(value, context, hops - 1));
    }

    private static ExpressionSyntax[] PartsOf(ExpressionSyntax value) => value switch
    {
        ParenthesizedExpressionSyntax inner => [inner.Expression],
        ConditionalExpressionSyntax either => [either.WhenTrue, either.WhenFalse],
        SwitchExpressionSyntax chosen => [.. chosen.Arms.Select(static arm => arm.Expression)],
        InterpolatedStringExpressionSyntax text => [.. text.Contents.OfType<InterpolationSyntax>().Select(static hole => hole.Expression)],
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression or (int)SyntaxKind.CoalesceExpression } joined => [joined.Left, joined.Right],
        _ => [],
    };

    private static bool HasSafeOrigin(ExpressionSyntax value, RuleContext context) =>
        IsCleaned(value) || IsFixed(context.SymbolOf(value)) || IsLocalized(value, context);

    private static bool IsCleaned(ExpressionSyntax value) =>
        value.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(static call => Cleans(CallSyntax.NameOf(call.Expression)));

    private static bool Cleans(string method) =>
        method.Contains("Sanitiz", StringComparison.OrdinalIgnoreCase) || method.Contains("Encode", StringComparison.OrdinalIgnoreCase);

    private static bool IsFixed(ISymbol? symbol) => symbol switch
    {
        IFieldSymbol { IsStatic: true, IsReadOnly: true } => true,
        IPropertySymbol { IsStatic: true } resource => BlazorTypes.Has(resource.ContainingType, "System.CodeDom.Compiler.GeneratedCodeAttribute"),
        _ => false,
    };

    private static bool IsLocalized(ExpressionSyntax value, RuleContext context) => value
        .DescendantNodesAndSelf()
        .OfType<ElementAccessExpressionSyntax>()
        .Any(looked => RuleGuards.IsNamed(context.TypeOf(looked), "Microsoft.Extensions.Localization.LocalizedString"));
}
