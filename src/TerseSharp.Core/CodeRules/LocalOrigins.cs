using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LocalOrigins
{
    public static VariableDeclaratorSyntax? DeclaredOnce(IdentifierNameSyntax name)
    {
        var member = ValueShapes.MemberOf(name);
        var declared = member.DescendantNodes()
            .OfType<VariableDeclaratorSyntax>()
            .Where(local => IsNamed(local.Identifier, name))
            .ToArray();

        return declared is [var only] && !IsWritten(member, name) ? only : null;
    }

    public static ExpressionSyntax? ValueOf(IdentifierNameSyntax name, RuleContext context) =>
        DeclaredOnce(name) is { Initializer.Value: var value } local && IsSame(name, local, context) ? value : null;

    private static bool IsSame(IdentifierNameSyntax name, VariableDeclaratorSyntax local, RuleContext context) =>
        context.Model is null || SymbolEqualityComparer.Default.Equals(context.SymbolOf(name), context.DeclaredBy(local));

    public static bool IsWritten(SyntaxNode scope, IdentifierNameSyntax name) => scope.DescendantNodes().Any(node => node switch
    {
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax target } => IsNamed(target.Identifier, name),
        ArgumentSyntax { Expression: IdentifierNameSyntax target } argument => IsNamed(target.Identifier, name) && !argument.RefKindKeyword.IsKind(SyntaxKind.None),
        _ => false,
    });

    private static bool IsNamed(SyntaxToken identifier, IdentifierNameSyntax name) =>
        string.Equals(identifier.ValueText, name.Identifier.ValueText, StringComparison.Ordinal);
}
