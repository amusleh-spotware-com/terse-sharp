using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextParts
{
    public static ImmutableArray<ExpressionSyntax> PartsOf(ExpressionSyntax text, RuleContext context)
    {
        ImmutableArray<ExpressionSyntax> parts = [.. Walk(text, context)];

        return parts.All(part => IsAppendable(context.TypeOf(part))) ? parts : [text];
    }

    public static string Appended(ImmutableArray<ExpressionSyntax> parts) =>
        string.Join(".", parts.Select(static part => "Append(" + RuleGuards.Shown(part) + ")"));

    public static bool IsAppendable(ITypeSymbol? type) => type is { SpecialType: >= SpecialType.System_Boolean and <= SpecialType.System_String };

    private static IEnumerable<ExpressionSyntax> Walk(ExpressionSyntax text, RuleContext context) =>
        text is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum && IsBuilt(sum, context) ? Walk(sum.Left, context).Append(sum.Right) : [text];

    private static bool IsBuilt(BinaryExpressionSyntax sum, RuleContext context) =>
        context.TypeOf(sum) is { SpecialType: SpecialType.System_String } && !context.ConstantOf(sum).HasValue;
}
