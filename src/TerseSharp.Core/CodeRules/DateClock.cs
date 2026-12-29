using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateClock
{
    public static bool MayRead(ExpressionSyntax expression) => ClockRead.Named(NameOf(Source(expression))).Kind is not ClockKind.Unknown;

    public static ClockKind KindOf(ExpressionSyntax expression, RuleContext context)
    {
        var source = Source(expression);

        if (!DateReads.IsDateTime(context.TypeOf(source)))
            return ClockKind.Unknown;

        if (DateReads.OnDate(source, context) && ClockRead.Named(NameOf(source)).Kind is var kind and not ClockKind.Unknown)
            return kind;

        return Stated(source, context) is var stated and not ClockKind.Unknown ? stated : FileTimes.KindOf(context.SymbolOf(source));
    }

    public static bool IsUtc(ExpressionSyntax expression, RuleContext context) =>
        NameOf(Source(expression)) is nameof(DateTime.UtcNow) or nameof(DateTimeOffset.UtcDateTime) or nameof(DateTime.ToUniversalTime) or nameof(TimeProvider.GetUtcNow)
        || KindOf(expression, context) is ClockKind.Utc;

    public static string Swapped(ExpressionSyntax expression)
    {
        var source = Source(expression);
        var shown = RuleGuards.Shown(expression);

        if (AccessOf(source) is not { } access)
            return shown;

        var call = source is InvocationExpressionSyntax ? "()" : "";

        return shown.Replace(source.ToString(), $"{access.Expression}.{ClockRead.Named(NameOf(source)).Other}{call}", StringComparison.Ordinal);
    }

    private static ExpressionSyntax Source(ExpressionSyntax expression) => DateReads.Bare(expression) switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(DateTime.Date) } day => Source(day.Expression),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } when access.Name.Identifier.ValueText.StartsWith("Add", StringComparison.Ordinal) => Source(access.Expression),
        { } bare => bare,
    };

    private static ClockKind Stated(ExpressionSyntax source, RuleContext context) => ArgumentsOf(source)
        .Where(argument => RuleGuards.IsNamed(context.TypeOf(argument.Expression), "System.DateTimeKind"))
        .Select(argument => context.ConstantOf(argument.Expression).Value)
        .FirstOrDefault() switch
        {
            (int)DateTimeKind.Utc => ClockKind.Utc,
            (int)DateTimeKind.Local => ClockKind.Local,
            _ => ClockKind.Unknown,
        };

    private static SeparatedSyntaxList<ArgumentSyntax> ArgumentsOf(ExpressionSyntax source) => source switch
    {
        InvocationExpressionSyntax call => call.ArgumentList.Arguments,
        BaseObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
        _ => default,
    };

    private static MemberAccessExpressionSyntax? AccessOf(ExpressionSyntax source) => source switch
    {
        MemberAccessExpressionSyntax access => access,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access,
        _ => null,
    };

    private static string NameOf(ExpressionSyntax source) => AccessOf(source)?.Name.Identifier.ValueText ?? "";
}
