using Microsoft.CodeAnalysis;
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

    public static SyntaxNode Whole(InvocationExpressionSyntax call)
    {
        SyntaxNode whole = call;

        while (whole.Parent is ConditionalAccessExpressionSyntax access && access.WhenNotNull == whole)
            whole = access;

        return whole;
    }
}
