using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormatSites
{
    public static bool IsDateOrTime(ITypeSymbol? type) =>
        DateReads.IsDate(type) || RuleGuards.IsNamed(type, "System.TimeOnly") || RuleGuards.IsNamed(type, "System.TimeSpan");

    public static string? CustomFormat(ArgumentSyntax argument, RuleContext context) =>
        context.ConstantOf(argument.Expression).Value is string { Length: > 1 } format ? format : null;

    public static DateFormatSite? InCall(InvocationExpressionSyntax call, RuleContext context)
    {
        var arguments = call.ArgumentList.Arguments;

        return context.SymbolOf(call)?.ContainingType is { } owner && IsDateOrTime(owner) && CustomFormat(arguments[0], context) is { } format
            ? new((call.Expression as MemberAccessExpressionSyntax)?.Expression, format, owner) { FollowsCulture = arguments.Count is 1 || context.ConstantOf(arguments[1].Expression).HasValue }
            : null;
    }

    public static DateFormatSite? InHole(InterpolationSyntax hole, RuleContext context)
    {
        var held = context.TypeOf(hole.Expression);

        return hole.FormatClause?.FormatStringToken.ValueText is { Length: > 1 } format && DateReads.Unwrapped(held) is { } type && IsDateOrTime(type)
            ? new(hole.Expression, format, type) { IsHole = true, IsNullable = !IsDateOrTime(held), FollowsCulture = IsPlainText(hole.Parent, context) }
            : null;
    }

    private static bool IsPlainText(SyntaxNode? text, RuleContext context) =>
        text is InterpolatedStringExpressionSyntax whole && context.ConvertedTypeOf(whole) is { SpecialType: SpecialType.System_String };
}
