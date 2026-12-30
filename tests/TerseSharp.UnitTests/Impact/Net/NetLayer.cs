using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetLayer
{
    private static readonly string[] Marks = ["[System.CLSCompliant(false)] ", "[System.Obsolete(\"old\")] ", "[Lib.Mark] "];

    public static string[] Declared(string text, CSharpParseOptions options) =>
    [
        .. CSharpSyntaxTree.ParseText(text, options).GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(static type => type.Identifier.ValueText),
    ];

    public static string Touched(string text, CSharpParseOptions options)
    {
        var tree = CSharpSyntaxTree.ParseText(text, options).GetRoot();
        var bodies = tree.DescendantNodes().Where(IsBody);

        return tree.ReplaceNodes(bodies, static (_, body) => Touched(body)).ToFullString();
    }

    public static string Dressed(string text, CSharpParseOptions options, Random random)
    {
        var tree = CSharpSyntaxTree.ParseText(text, options).GetRoot();
        var members = tree.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(static member => member is not BaseNamespaceDeclarationSyntax and not GlobalStatementSyntax).ToArray();

        if (members is [])
            return text;

        var at = members[random.Next(members.Length)].SpanStart;
        var mark = random.Next(Marks.Length + 1);

        return text.Insert(at, mark < Marks.Length ? Marks[mark] : "/** <summary>Said.</summary> */ ");
    }

    private static bool IsBody(SyntaxNode node) => node switch
    {
        ArrowExpressionClauseSyntax { Expression: var expression } => IsWrapped(expression),
        BlockSyntax { Parent: BaseMethodDeclarationSyntax or AccessorDeclarationSyntax } => true,
        EqualsValueClauseSyntax { Value: var value, Parent.Parent.Parent: FieldDeclarationSyntax field } => !field.Modifiers.Any(SyntaxKind.ConstKeyword) && IsWrapped(value),
        _ => false,
    };

    private static bool IsWrapped(ExpressionSyntax expression) =>
        expression is not (InvocationExpressionSyntax or AssignmentExpressionSyntax or AwaitExpressionSyntax or ThrowExpressionSyntax or RefExpressionSyntax or PostfixUnaryExpressionSyntax or InitializerExpressionSyntax or ParenthesizedExpressionSyntax);

    private static SyntaxNode Touched(SyntaxNode body) => body switch
    {
        ArrowExpressionClauseSyntax arrow => arrow.WithExpression(SyntaxFactory.ParenthesizedExpression(arrow.Expression)),
        EqualsValueClauseSyntax initializer => initializer.WithValue(SyntaxFactory.ParenthesizedExpression(initializer.Value)),
        BlockSyntax block => block.WithStatements(block.Statements.Insert(0, SyntaxFactory.Block())),
        _ => body,
    };
}
