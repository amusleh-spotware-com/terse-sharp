using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DroppedCall
{
    private const string Configured = "ConfigureAwait";

    private const string Discard = "_";

    public static bool IsOne(SyntaxNode call) => call.Parent switch
    {
        ExpressionStatementSyntax or ArrowExpressionClauseSyntax { Parent: BaseMethodDeclarationSyntax } => true,
        ConditionalAccessExpressionSyntax access => access.WhenNotNull == call && IsOne(access),
        AwaitExpressionSyntax or ParenthesizedExpressionSyntax => IsOne(call.Parent),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: Configured, Parent: InvocationExpressionSyntax configured } => IsOne(configured),
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: Discard } } discarded => IsOne(discarded),
        _ => false,
    };

    public static ExpressionSyntax? ValueOf(SyntaxNode node) => node switch
    {
        ExpressionStatementSyntax statement => statement.Expression,
        ArrowExpressionClauseSyntax { Parent: { } member } arrow when ReturnsNothing(member) => arrow.Expression,
        _ => null,
    };

    public static bool IsUnused(ExpressionSyntax value) => value.Parent is { } user && ValueOf(user) == value;

    private static bool ReturnsNothing(SyntaxNode member) => member switch
    {
        ConstructorDeclarationSyntax or DestructorDeclarationSyntax => true,
        AccessorDeclarationSyntax accessor => !accessor.IsKind(SyntaxKind.GetAccessorDeclaration),
        MethodDeclarationSyntax method => IsNothing(method.ReturnType, method.Modifiers),
        LocalFunctionStatementSyntax local => IsNothing(local.ReturnType, local.Modifiers),
        _ => false,
    };

    private static bool IsNothing(TypeSyntax returned, SyntaxTokenList modifiers) => returned switch
    {
        PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword } => true,
        IdentifierNameSyntax { Identifier.ValueText: "Task" or "ValueTask" } => modifiers.Any(SyntaxKind.AsyncKeyword),
        _ => false,
    };

    public static SyntaxNode Whole(InvocationExpressionSyntax call)
    {
        SyntaxNode whole = call;

        while (whole.Parent is ConditionalAccessExpressionSyntax access && access.WhenNotNull == whole)
            whole = access;

        return whole;
    }
}
