using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EnclosingLoop
{
    public static SyntaxNode? Around(SyntaxNode node) => node.Ancestors()
        .TakeWhile(static outer => outer is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
        .FirstOrDefault(outer => Repeats(outer, node));

    public static bool Declares(SyntaxNode loop, ISymbol symbol) =>
        symbol.DeclaringSyntaxReferences.Any(declared => declared.SyntaxTree == loop.SyntaxTree && loop.Span.Contains(declared.Span));

    public static IEnumerable<IdentifierNameSyntax> UsesOf(SyntaxNode loop, ISymbol symbol, RuleContext context) => loop.DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Where(use => string.Equals(use.Identifier.ValueText, symbol.Name, StringComparison.Ordinal) && SymbolEqualityComparer.Default.Equals(context.SymbolOf(use), symbol));

    public static bool EndsWith(SyntaxNode node) =>
        node.FirstAncestorOrSelf<StatementSyntax>() is { } statement && (statement is ReturnStatementSyntax or ThrowStatementSyntax || (EndsAfter(statement) && !statement.DescendantNodes().Any(static inner => inner is ContinueStatementSyntax)));

    public static bool Writes(SyntaxNode loop, string member) => loop.DescendantNodes()
        .Select(WrittenBy)
        .OfType<ExpressionSyntax>()
        .Any(written => written is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax && string.Equals(CallSyntax.NameOf(written), member, StringComparison.Ordinal));

    private static ExpressionSyntax? WrittenBy(SyntaxNode node) => node switch
    {
        AssignmentExpressionSyntax write => write.Left,
        PostfixUnaryExpressionSyntax step => step.Operand,
        PrefixUnaryExpressionSyntax step => step.Operand,
        _ => null,
    };

    public static bool EndsAfter(StatementSyntax statement) =>
        statement.Parent is BlockSyntax { Statements: [.., BreakStatementSyntax or ReturnStatementSyntax or ThrowStatementSyntax] };

    private static bool Repeats(SyntaxNode outer, SyntaxNode node) => outer switch
    {
        CommonForEachStatementSyntax loop => loop.Statement.Span.Contains(node.Span),
        ForStatementSyntax loop => loop.Declaration?.Span.Contains(node.Span) is not true,
        WhileStatementSyntax or DoStatementSyntax => true,
        _ => false,
    };
}
