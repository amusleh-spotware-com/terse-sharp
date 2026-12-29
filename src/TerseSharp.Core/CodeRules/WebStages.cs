using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebStages
{
    public static CodeRule InProduct(CodeRule rule) => rule with
    {
        Judge = (node, context) => rule.Judge(node, context) is { IsDefaultOrEmpty: false } hits && !context.IsTest && !IsForDevelopment(node) ? hits : [],
    };

    private static bool IsForDevelopment(SyntaxNode node) =>
        node.Ancestors().Any(outer => IsGate(outer, node) || IsAfterExit(outer)) || IsInDebugRegion(node);

    private static bool IsGate(SyntaxNode outer, SyntaxNode node) => outer switch
    {
        IfStatementSyntax gate => Means(gate.Condition, gate.Statement.Span.Contains(node.Span)),
        ConditionalExpressionSyntax choice => Means(choice.Condition, choice.WhenTrue.Span.Contains(node.Span)),
        MethodDeclarationSyntax method => method.Identifier.ValueText.Contains("Development", StringComparison.Ordinal),
        _ => false,
    };

    private static bool IsAfterExit(SyntaxNode outer) => outer is StatementSyntax { Parent: BlockSyntax block } step && block.Statements
        .TakeWhile(other => other != step)
        .OfType<IfStatementSyntax>()
        .Any(static gate => Leaves(gate.Statement) && Means(gate.Condition, false));

    private static bool Leaves(StatementSyntax statement) => statement switch
    {
        ReturnStatementSyntax or ThrowStatementSyntax => true,
        BlockSyntax { Statements: [.., var last] } => Leaves(last),
        _ => false,
    };

    private static bool Means(ExpressionSyntax condition, bool holds) => OperandSyntax.Stripped(condition) switch
    {
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => Means(not.Operand, !holds),
        IdentifierNameSyntax name when LocalOrigins.DeclaredOnce(name)?.Initializer is { Value: var origin } => Means(origin, holds),
        var test => test.ToString().Contains(holds ? "Development" : "IsProduction", StringComparison.OrdinalIgnoreCase),
    };

    private static bool IsInDebugRegion(SyntaxNode node) => node.SyntaxTree.GetRoot()
        .DescendantNodes(static part => part.ContainsDirectives, descendIntoTrivia: true)
        .LastOrDefault(part => part.SpanStart < node.SpanStart && part is IfDirectiveTriviaSyntax or EndIfDirectiveTriviaSyntax) is IfDirectiveTriviaSyntax { Condition: var symbol }
        && symbol.ToString().StartsWith("DEBUG", StringComparison.Ordinal);
}
