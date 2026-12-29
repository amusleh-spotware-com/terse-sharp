using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiSizes
{
    public static ExpressionSyntax? Returned(MethodDeclarationSyntax method, string available) => IsBounded(method, available)
        ? null
        : ReturnedFrom(method).FirstOrDefault(value => IsNamed(value, available) && !IsTested(value, available));

    private static IEnumerable<ExpressionSyntax> ReturnedFrom(MethodDeclarationSyntax method) => method.ExpressionBody is { Expression: var value }
        ? [value]
        : method.DescendantNodes()
            .OfType<ReturnStatementSyntax>()
            .Where(step => AsyncScope.FunctionOf(step) == method)
            .Select(static step => step.Expression)
            .OfType<ExpressionSyntax>();

    private static bool IsBounded(MethodDeclarationSyntax method, string available) =>
        UiSyntax.Names(method, static name => name.Contains("Infinity", StringComparison.Ordinal) || name is "IsFinite")
        || method.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(set => IsNamed(UiSyntax.RootOf(set.Left), available));

    private static bool IsTested(ExpressionSyntax value, string available) => value
        .Ancestors()
        .OfType<IfStatementSyntax>()
        .Any(test => test.Condition.DescendantNodesAndSelf().Any(part => IsNamed(part, available)));

    private static bool IsNamed(SyntaxNode node, string name) =>
        node is IdentifierNameSyntax used && used.Identifier.ValueText.Equals(name, StringComparison.Ordinal);
}
