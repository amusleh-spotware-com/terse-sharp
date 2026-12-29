using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebTexts
{
    private const int Deepest = 32;

    private static readonly FrozenSet<string> Keeping = FrozenSet.Create(
        StringComparer.Ordinal,
        "Trim", "TrimStart", "TrimEnd", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "ToString");

    public static bool IsPathJoin(ExpressionSyntax call) =>
        call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Combine" or "Join", Expression: var owner } } && CallSyntax.NameOf(owner) is "Path";

    public static ImmutableArray<TextPart> Parts(ExpressionSyntax text, RuleContext context) => [.. Split(text, context, [], 0)];

    public static IEnumerable<ExpressionSyntax> Values(ExpressionSyntax text, RuleContext context) =>
        Parts(text, context).Select(static part => part.Value).OfType<ExpressionSyntax>();

    public static IEnumerable<ExpressionSyntax> Choices(ExpressionSyntax text, RuleContext context) => [.. Choices(text, context, [], 0)];

    public static ExpressionSyntax? UncheckedLead(ExpressionSyntax text, RuleContext context) => Choices(text, context)
        .Select(choice => Split(choice, context, [], 0).FirstOrDefault(static part => part.Constant is not "").Value)
        .OfType<ExpressionSyntax>()
        .FirstOrDefault(value => WebInputs.IsFromRequest(value, context) && !WebGuards.IsJudged(value, context));

    private static IEnumerable<ExpressionSyntax> Choices(ExpressionSyntax text, RuleContext context, HashSet<string> seen, int depth)
    {
        var bare = OperandSyntax.Stripped(text);
        var next = TextPieces.IsFirstVisit(bare, seen) ? TextPieces.Alternatives(bare, context) : [];

        return next.IsEmpty || depth > Deepest ? [bare] : next.SelectMany(choice => Choices(choice, context, seen, depth + 1));
    }

    private static IEnumerable<TextPart> Split(ExpressionSyntax text, RuleContext context, HashSet<string> seen, int depth)
    {
        var bare = OperandSyntax.Stripped(text);

        if (context.ConstantOf(bare) is { HasValue: true, Value: var constant })
            return [new(constant as string ?? "", null)];

        var pieces = TextPieces.IsFirstVisit(bare, seen) ? PiecesOf(bare, context) : [];

        return pieces.IsEmpty || depth > Deepest
            ? [new(null, bare)]
            : pieces.SelectMany(piece => piece.Value is { } value ? Split(value, context, seen, depth + 1) : [piece]);
    }

    private static ImmutableArray<TextPart> PiecesOf(ExpressionSyntax bare, RuleContext context)
    {
        if (Inner(bare, context) is { } inner)
            return [new(null, inner)];

        return IsPathJoin(bare)
            ? [.. CallArguments.ListOf(bare).Select(static argument => new TextPart(null, argument.Expression))]
            : TextPieces.Pieces(bare, context);
    }

    private static ExpressionSyntax? Inner(ExpressionSyntax bare, RuleContext context) => bare switch
    {
        PostfixUnaryExpressionSyntax asserted => asserted.Operand,
        CastExpressionSyntax cast => cast.Expression,
        ConditionalAccessExpressionSyntax access => access.WhenNotNull,
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var address, ..] } when RuleGuards.IsNamed(context.TypeOf(bare), "System.Uri") => address.Expression,
        InvocationExpressionSyntax call => Kept(call, context),
        _ => null,
    };

    private static ExpressionSyntax? Kept(InvocationExpressionSyntax call, RuleContext context) => CallSyntax.NameOf(call.Expression) switch
    {
        "GetFullPath" when call.ArgumentList.Arguments is [var path, ..] => path.Expression,
        var name when Keeping.Contains(name) && CallSyntax.ReceiverOf(call.Expression) is { } receiver && WebInputs.IsText(context.TypeOf(receiver)) => receiver,
        _ => null,
    };
}
