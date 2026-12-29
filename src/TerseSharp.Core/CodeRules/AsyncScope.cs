using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AsyncScope
{
    public static SyntaxNode? FunctionOf(SyntaxNode node) => node.Ancestors().FirstOrDefault(IsFunction);

    public static bool IsAsync(SyntaxNode? function) => function switch
    {
        AnonymousFunctionExpressionSyntax lambda => lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
        LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.AsyncKeyword),
        MethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.AsyncKeyword),
        _ => false,
    };

    public static bool CanAwaitAt(SyntaxNode node) =>
        IsAsync(FunctionOf(node)) && !node.Ancestors().TakeWhile(static outer => !IsFunction(outer)).Any(ForbidsAwait);

    public static string? NameOf(SyntaxNode? function) => function switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        LocalFunctionStatementSyntax local => local.Identifier.ValueText,
        _ => null,
    };

    public static string AwaitFix(SyntaxNode node, string awaited)
    {
        var function = FunctionOf(node);

        if (function is GlobalStatementSyntax || IsAsync(function))
            return "await " + awaited;

        return NameOf(function) is { } name
            ? string.Create(CultureInfo.InvariantCulture, $"make {name} async and await {awaited}")
            : "move the call to an async method and await " + awaited;
    }

    public static bool IsFunction(SyntaxNode node) =>
        node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax;

    private static bool ForbidsAwait(SyntaxNode node) =>
        node is LockStatementSyntax or CatchFilterClauseSyntax or QueryBodySyntax or UnsafeStatementSyntax;
}
