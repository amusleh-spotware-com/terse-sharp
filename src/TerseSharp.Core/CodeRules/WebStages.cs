using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebStages
{
    private const int Deepest = 4;

    public static CodeRule InProduct(CodeRule rule) => rule with
    {
        Judge = (node, context) => rule.Judge(node, context) is { IsDefaultOrEmpty: false } hits && !context.IsTest && !IsForDevelopment(node, context) ? hits : [],
    };

    private static bool IsForDevelopment(SyntaxNode node, RuleContext context) =>
        node.Ancestors().Any(outer => IsGate(outer, node, context) || IsAfterExit(outer, context)) || IsInDebugRegion(node);

    private static bool IsGate(SyntaxNode outer, SyntaxNode node, RuleContext context) => outer switch
    {
        IfStatementSyntax gate => Means(gate.Condition, gate.Statement.Span.Contains(node.Span), context, 0),
        ConditionalExpressionSyntax choice => Means(choice.Condition, choice.WhenTrue.Span.Contains(node.Span), context, 0),
        MethodDeclarationSyntax method => method.Identifier.ValueText.Contains("Development", StringComparison.Ordinal),
        _ => false,
    };

    private static bool IsAfterExit(SyntaxNode outer, RuleContext context) => outer is StatementSyntax { Parent: BlockSyntax block } step && block.Statements
        .TakeWhile(other => other != step)
        .OfType<IfStatementSyntax>()
        .Any(gate => Leaves(gate.Statement) && Means(gate.Condition, false, context, 0));

    private static bool Leaves(StatementSyntax statement) => statement switch
    {
        ReturnStatementSyntax or ThrowStatementSyntax => true,
        BlockSyntax { Statements: [.., var last] } => Leaves(last),
        _ => false,
    };

    private static bool Means(ExpressionSyntax condition, bool holds, RuleContext context, int hops) => hops <= Deepest && OperandSyntax.Stripped(condition) switch
    {
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => Means(not.Operand, !holds, context, hops),
        IdentifierNameSyntax name when LocalOrigins.ValueOf(name, context) is { } origin => Means(origin, holds, context, hops + 1),
        var test => test.ToString().Contains(holds ? "Development" : "IsProduction", StringComparison.OrdinalIgnoreCase),
    };

    private static bool IsInDebugRegion(SyntaxNode node) => node.SyntaxTree.GetRoot()
        .DescendantNodes(static part => part.ContainsDirectives, descendIntoTrivia: true)
        .LastOrDefault(part => part.SpanStart < node.SpanStart && part is IfDirectiveTriviaSyntax or EndIfDirectiveTriviaSyntax) is IfDirectiveTriviaSyntax { Condition: var symbol }
        && symbol.ToString().StartsWith("DEBUG", StringComparison.Ordinal);
}
