using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextPieces
{
    public static ImmutableArray<ExpressionSyntax> Alternatives(ExpressionSyntax text, RuleContext context) => text switch
    {
        ConditionalExpressionSyntax choice => [choice.WhenTrue, choice.WhenFalse],
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } choice => [choice.Left, choice.Right],
        SwitchExpressionSyntax choice => [.. choice.Arms.Select(static arm => arm.Expression)],
        IdentifierNameSyntax name when Origin(name, context) is { } origin => [origin],
        _ => [],
    };

    public static ImmutableArray<TextPart> Pieces(ExpressionSyntax text, RuleContext context) => text switch
    {
        InterpolatedStringExpressionSyntax filled => [.. filled.Contents.Select(Piece)],
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } joined => [Part(joined.Left), Part(joined.Right)],
        InvocationExpressionSyntax call => Called(call, context),
        _ => [.. Alternatives(text, context).Select(Part)],
    };

    public static bool IsFirstVisit(ExpressionSyntax text, HashSet<string> seen) =>
        text is not IdentifierNameSyntax name || seen.Add(name.Identifier.ValueText);

    private static ExpressionSyntax? Origin(IdentifierNameSyntax name, RuleContext context) =>
        context.SymbolOf(name) is ILocalSymbol ? LocalOrigins.ValueOf(name, context) : null;

    private static ImmutableArray<TextPart> Called(InvocationExpressionSyntax call, RuleContext context) =>
        (context.SymbolOf(call), call.ArgumentList.Arguments) switch
        {
            (IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String } target, var arguments) => Text(target, arguments, context),
            (IMethodSymbol { Name: "Select" }, [{ Expression: LambdaExpressionSyntax { ExpressionBody: { } body } }]) => [Part(body)],
            (IMethodSymbol { Name: "ToArray" or "ToList" }, []) when CallSyntax.ReceiverOf(call.Expression) is { } source => [Part(source)],
            _ => [],
        };

    private static ImmutableArray<TextPart> Text(IMethodSymbol target, SeparatedSyntaxList<ArgumentSyntax> arguments, RuleContext context) => target.Name switch
    {
        nameof(string.Concat) => [.. arguments.Select(static argument => Part(argument.Expression))],
        nameof(string.Join) => [.. arguments.Skip(1).Select(static argument => Part(argument.Expression))],
        nameof(string.Format) => Formatted(arguments, target.Parameters[0].Name is "format" ? 0 : 1, context),
        _ => [],
    };

    private static ImmutableArray<TextPart> Formatted(SeparatedSyntaxList<ArgumentSyntax> arguments, int at, RuleContext context) =>
        arguments.Count > at && context.ConstantOf(arguments[at].Expression) is { HasValue: true, Value: string format }
            ? [.. arguments.Skip(at + 1).SelectMany((argument, index) => Filled(format, index, argument))]
            : [];

    private static TextPart[] Filled(string format, int index, ArgumentSyntax argument)
    {
        var hole = format.IndexOf(string.Create(CultureInfo.InvariantCulture, $"{{{index}"), StringComparison.Ordinal);

        return [new(hole < 0 ? "" : format[..hole], null), Part(argument.Expression)];
    }

    private static TextPart Piece(InterpolatedStringContentSyntax content) => content switch
    {
        InterpolationSyntax hole => Part(hole.Expression),
        InterpolatedStringTextSyntax text => new(text.TextToken.ValueText, null),
        _ => new("", null),
    };

    private static TextPart Part(ExpressionSyntax value) => new(null, value);
}
