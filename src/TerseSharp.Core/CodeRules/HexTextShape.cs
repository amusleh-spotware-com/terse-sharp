using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class HexTextShape
{
    private const string Converter = "System.Convert";

    public static CodeRule Rule { get; } = new(PolicyRule.ExtraCopy, [SyntaxKind.InvocationExpression], Judge);

    public static RuleHit? HitOf(ExpressionSyntax text, RuleContext context)
    {
        if (FormatOf(text) is not { } format || LoopOver(text) is not { } loop || !IsBytes(context.TypeOf(loop.Expression)))
            return null;

        var bytes = RuleGuards.Shown(loop.Expression);

        return Converted(bytes, format, context) is { } converted ? new("formats " + bytes + " as text one byte at a time", converted + " instead of the loop") : null;
    }

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax append || !AppendShapes.IsAppend(append) || FormatOf(append.ArgumentList.Arguments[0].Expression) is null)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return AppendShapes.IsBuilder(append, context) && HitOf(append.ArgumentList.Arguments[0].Expression, context) is { } hit ? [hit] : [];
    }

    private static string? FormatOf(ExpressionSyntax text) => text is InvocationExpressionSyntax
    {
        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(ToString), Expression: IdentifierNameSyntax },
        ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax { Token.ValueText: "x2" or "X2" } format }],
    }
        ? format.Token.ValueText
        : null;

    private static ForEachStatementSyntax? LoopOver(ExpressionSyntax text) =>
        text.FirstAncestorOrSelf<ForEachStatementSyntax>() is { } loop && IsWholeBody(loop.Statement, text) && IsItem(text, loop) ? loop : null;

    private static bool IsWholeBody(StatementSyntax body, ExpressionSyntax text) => body switch
    {
        BlockSyntax { Statements: [var only] } => IsWholeBody(only, text),
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax add } => add.Right == text,
        ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } } append } => append.ArgumentList.Arguments is [{ Expression: var added }] && added == text,
        _ => false,
    };

    private static bool IsItem(ExpressionSyntax text, ForEachStatementSyntax loop) =>
        text is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax item } }
        && string.Equals(item.Identifier.ValueText, loop.Identifier.ValueText, StringComparison.Ordinal);

    private static bool IsBytes(ITypeSymbol? type) => type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte } || ByteViews.IsSpan(type);

    private static string? Converted(string bytes, string format, RuleContext context) => format switch
    {
        _ when !context.Resolves(Converter, "ToHexString") => null,
        "X2" => "Convert.ToHexString(" + bytes + ")",
        _ when context.Resolves(Converter, "ToHexStringLower") => "Convert.ToHexStringLower(" + bytes + ")",
        _ => "Convert.ToHexString(" + bytes + ").ToLowerInvariant()",
    };
}
