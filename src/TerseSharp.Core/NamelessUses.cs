using System.Buffers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class NamelessUses
{
    private static readonly SearchValues<char> Endings = SearchValues.Create(")]+-*/%&|^!~=<>?");

    public static bool IsNameless(string name) => name is [.., var last] && Endings.Contains(last);

    public static InactiveName[] Inactive(SyntaxNode root)
    {
        TextSpan[] hidden =
        [
            .. root.DescendantTrivia(static node => node.ContainsDirectives)
                .Where(static trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia))
                .Select(static trivia => trivia.Span),
        ];

        return hidden is [] ? [] : [.. Every(root).Where(use => Array.Exists(hidden, span => span.Contains(use.Position)))];
    }

    public static IEnumerable<InactiveName> Every(SyntaxNode root)
    {
        var whole = root.ContainsDirectives ? Unconditional(root) : root;
        var lines = whole.SyntaxTree.GetText().Lines;

        return whole.DescendantNodes()
            .Select(Written)
            .OfType<Use>()
            .Where(static use => IsNameless(use.Spelling))
            .Select(use => new InactiveName(use.Spelling, use.At.SpanStart, lines.GetLineFromPosition(use.At.SpanStart).LineNumber + 1) { Arguments = use.Arguments });
    }

    private static Use? Written(SyntaxNode node) => node switch
    {
        BracketedArgumentListSyntax indexed => new(NamelessShape.Indexer, indexed.Arguments.Count, indexed.OpenBracketToken),
        ImplicitObjectCreationExpressionSyntax created => new(NamelessShape.Creation, created.ArgumentList.Arguments.Count, created.NewKeyword),
        ConstructorInitializerSyntax chained => new(chained.IsKind(SyntaxKind.BaseConstructorInitializer) ? NamelessShape.Base : NamelessShape.This, chained.ArgumentList.Arguments.Count, chained.ThisOrBaseKeyword),
        ExpressionSyntax expression => Applied(expression),
        _ => null,
    };

    private static Use? Applied(ExpressionSyntax expression) => expression switch
    {
        BinaryExpressionSyntax binary => Operated(binary.OperatorToken, 2),
        AssignmentExpressionSyntax assigned when !assigned.IsKind(SyntaxKind.SimpleAssignmentExpression) => Operated(assigned.OperatorToken, 2),
        PrefixUnaryExpressionSyntax prefixed => Operated(prefixed.OperatorToken, 1),
        PostfixUnaryExpressionSyntax postfixed when !postfixed.IsKind(SyntaxKind.SuppressNullableWarningExpression) => Operated(postfixed.OperatorToken, 1),
        _ => null,
    };

    private static Use Operated(SyntaxToken token, int operands) => new(token.ValueText, operands, token);

    private static SyntaxNode Unconditional(SyntaxNode root)
    {
        var directives = root.DescendantTrivia(static node => node.ContainsDirectives)
            .Where(static trivia => trivia.IsDirective)
            .Select(static trivia => new TextChange(trivia.FullSpan, Blanked(trivia.ToFullString())));

        return CSharpSyntaxTree.ParseText(root.SyntaxTree.GetText().WithChanges(directives), (CSharpParseOptions)root.SyntaxTree.Options).GetRoot();
    }

    private static string Blanked(string directive) =>
        new([.. directive.Select(static character => character is '\r' or '\n' ? character : ' ')]);

    private readonly record struct Use(string Spelling, int Arguments, SyntaxToken At);
}
