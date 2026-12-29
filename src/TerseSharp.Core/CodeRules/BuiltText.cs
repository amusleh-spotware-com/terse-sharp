using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct TextPart(string? Constant, ExpressionSyntax? Value);

internal sealed record JoinedText(ExpressionSyntax Value, string Before)
{
    private static readonly string[] Fragments =
        ["sql", "query", "statement", "clause", "where", "filter", "condition", "fragment", "xpath", "expression", "json", "arguments", "args", "arg", "options", "flags"];

    private static readonly FrozenSet<string> Clauses = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "FROM", "INTO", "UPDATE", "TABLE", "JOIN", "BY", "VIEW", "INDEX", "SCHEMA", "DATABASE", "EXISTS", "PRAGMA");

    public string Shown => RuleGuards.Shown(Value);

    public bool IsFragment => !IsQuoted && Fragments.Any(fragment => Name.EndsWith(fragment, StringComparison.OrdinalIgnoreCase));

    public bool IsIdentifier => Before.AsSpan().TrimEnd() is [.., '[' or '`' or '.'] || Clauses.Contains(LastWord(Before));

    public string Slot => Name.TrimStart('_') is { Length: > 0 } name ? char.ToLowerInvariant(name[0]) + name[1..] : "value";

    private string Name => SourceName(Value);

    private bool IsQuoted => Before.AsSpan().TrimEnd() is [.., '\'' or '"' or '%' or '=' or '*'];

    private static string LastWord(string text)
    {
        var words = text.AsSpan().TrimEnd(" \t\r\n\"");

        return words[(words.LastIndexOfAny(" \t\r\n(") + 1)..].ToString();
    }

    private static string SourceName(ExpressionSyntax value) => OperandSyntax.Stripped(value) switch
    {
        InvocationExpressionSyntax call => CallSyntax.ReceiverOf(call.Expression) is { } receiver ? SourceName(receiver) : "",
        ConditionalAccessExpressionSyntax access => SourceName(access.WhenNotNull),
        var name => CallSyntax.NameOf(name),
    };
}

internal static class BuiltText
{
    private const int Deepest = 64;

    public static ImmutableArray<TextPart> Parts(ExpressionSyntax text, RuleContext context) => [.. Split(text, context, [], 0)];

    public static string Constants(ExpressionSyntax text, RuleContext context) =>
        string.Concat(Parts(text, context).Select(static part => part.Constant));

    public static IEnumerable<JoinedText> Outside(ExpressionSyntax text, RuleContext context) =>
        [.. Choices(text, context, [], 0).SelectMany(choice => Joined(Parts(choice, context), context))];

    private static IEnumerable<JoinedText> Joined(ImmutableArray<TextPart> parts, RuleContext context) => parts.Length < 2
        ? []
        : parts.Select((_, index) => Joint(parts, index, context)).OfType<JoinedText>();

    private static JoinedText? Joint(ImmutableArray<TextPart> parts, int index, RuleContext context) =>
        parts[index].Value is { } value && TextOrigins.IsOutside(value, context)
            ? new(value, index is 0 ? "" : parts[index - 1].Constant ?? "")
            : null;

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

        var pieces = TextPieces.IsFirstVisit(bare, seen) ? TextPieces.Pieces(bare, context) : [];

        return pieces.IsEmpty || depth > Deepest
            ? [new(null, bare)]
            : pieces.SelectMany(piece => piece.Value is { } value ? Split(value, context, seen, depth + 1) : [piece]);
    }
}
