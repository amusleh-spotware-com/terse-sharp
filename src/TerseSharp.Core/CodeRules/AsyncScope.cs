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

    public static string AwaitFix(SyntaxNode node, string awaited, RuleContext context)
    {
        var function = FunctionOf(node);

        if (function is GlobalStatementSyntax || IsAsync(function))
            return "await " + awaited;

        return NameOf(function) switch
        {
            null => "move the call to an async method and await " + awaited,
            "Dispose" => string.Create(CultureInfo.InvariantCulture, $"implement IAsyncDisposable and await {awaited} in DisposeAsync"),
            var name when HasFixedSignature(function, context) => string.Create(CultureInfo.InvariantCulture, $"await {awaited} in an async caller, {name} cannot become async"),
            var name => string.Create(CultureInfo.InvariantCulture, $"make {name} async and await {awaited}"),
        };
    }

    public static bool IsFunction(SyntaxNode node) =>
        node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax;

    private static bool ForbidsAwait(SyntaxNode node) =>
        node is LockStatementSyntax or CatchFilterClauseSyntax or QueryBodySyntax or UnsafeStatementSyntax;

    private static bool HasFixedSignature(SyntaxNode? function, RuleContext context) =>
        function is MethodDeclarationSyntax method && !method.ReturnType.ToString().Contains(nameof(Task), StringComparison.Ordinal) && IsForced(method, context);

    private static bool IsForced(MethodDeclarationSyntax method, RuleContext context) =>
        method.Modifiers.Any(SyntaxKind.OverrideKeyword) || (context.DeclaredBy(method) is IMethodSymbol declared && IsPromised(declared, context));

    private static bool IsPromised(IMethodSymbol method, RuleContext context) => PackedApi.Shows(method, context) || method.ContainingType.AllInterfaces
        .Where(static contract => contract.DeclaringSyntaxReferences.IsEmpty)
        .SelectMany(contract => contract.GetMembers(method.Name))
        .Any(member => MethodTwins.IsSame(method.ContainingType.FindImplementationForInterfaceMember(member), method));
}
