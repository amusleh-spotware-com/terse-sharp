using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextLook
{
    private const string CurrentCulture = "StringComparison.CurrentCulture";

    private static readonly FrozenDictionary<string, string> Implied = new Dictionary<string, string>
    {
        [nameof(string.StartsWith)] = CurrentCulture,
        [nameof(string.EndsWith)] = CurrentCulture,
        [nameof(string.IndexOf)] = CurrentCulture,
        [nameof(string.Contains)] = "StringComparison.Ordinal",
    }.ToFrozenDictionary();

    public static bool IsRead(ExpressionSyntax text) => text.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == text && (access.Name.Identifier.ValueText is nameof(string.Length) || IsCall(access)),
        BinaryExpressionSyntax comparison => comparison.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression,
        _ => false,
    };

    public static string? Rewritten(ExpressionSyntax text, string span, RuleContext context) => text.Parent switch
    {
        _ when !IsRead(text) => null,
        BinaryExpressionSyntax comparison => Compared(comparison, text, span, context),
        MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax call } => Called(call, span, context),
        _ => span + ".Length",
    };

    private static bool IsCall(MemberAccessExpressionSyntax access) => access.Parent is InvocationExpressionSyntax
        && (access.Name.Identifier.ValueText is nameof(string.Equals) || Implied.ContainsKey(access.Name.Identifier.ValueText));

    private static string? Compared(BinaryExpressionSyntax comparison, ExpressionSyntax text, string span, RuleContext context)
    {
        var other = comparison.Left == text ? comparison.Right : comparison.Left;

        if (context.TypeOf(other) is not { SpecialType: SpecialType.System_String } || SpanMembers.Waits(other))
            return null;

        return (comparison.IsKind(SyntaxKind.NotEqualsExpression) ? "!" : "") + span + ".SequenceEqual(" + RuleGuards.Shown(other) + ")";
    }

    private static string? Called(InvocationExpressionSyntax call, string span, RuleContext context)
    {
        if (context.SymbolOf(call) is not IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String } method || SpanMembers.Waits(call.ArgumentList))
            return null;

        var member = method.Name;
        var arguments = string.Join(", ", call.ArgumentList.Arguments.Select(RuleGuards.Shown));

        return method.Parameters switch
        {
            [{ Type.SpecialType: SpecialType.System_String }] => WithComparison(member, span, arguments, context),
            [{ Type.SpecialType: SpecialType.System_Char }] when SpanMembers.TakesElement(context, member) => span + "." + member + "(" + arguments + ")",
            [{ Type.SpecialType: SpecialType.System_String }, { Type.Name: nameof(StringComparison) }] when SpanMembers.TakesComparison(context, member) => span + "." + member + "(" + arguments + ")",
            _ => null,
        };
    }

    private static string? WithComparison(string member, string span, string arguments, RuleContext context) => member switch
    {
        nameof(string.Equals) => span + ".SequenceEqual(" + arguments + ")",
        _ when SpanMembers.TakesComparison(context, member) => span + "." + member + "(" + arguments + ", " + Implied[member] + ")",
        _ => null,
    };
}
