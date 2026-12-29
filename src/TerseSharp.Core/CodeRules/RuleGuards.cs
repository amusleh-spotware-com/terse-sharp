using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RuleGuards
{
    public static bool IsInQuery(SyntaxNode node, RuleContext context) =>
        context.Model is not null && node.Ancestors().Any(ancestor => IsTranslated(ancestor, context));

    public static bool HasOwnEquality(ITypeSymbol? type)
    {
        for (var current = type; current is { SpecialType: SpecialType.None }; current = current.BaseType)
        {
            if (DeclaresEquality(current))
                return true;
        }

        return false;
    }

    private static bool DeclaresEquality(ITypeSymbol type) =>
        type.GetMembers(WellKnownMemberNames.EqualityOperatorName).OfType<IMethodSymbol>().Any(static member => member is { MethodKind: MethodKind.UserDefinedOperator, IsImplicitlyDeclared: false });

    public static bool IsRepeatable(ExpressionSyntax expression) => !expression
        .DescendantNodesAndSelf()
        .Any(static node => node is InvocationExpressionSyntax or AssignmentExpressionSyntax or AwaitExpressionSyntax or BaseObjectCreationExpressionSyntax
            || node.IsKind(SyntaxKind.PostIncrementExpression)
            || node.IsKind(SyntaxKind.PostDecrementExpression)
            || node.IsKind(SyntaxKind.PreIncrementExpression)
            || node.IsKind(SyntaxKind.PreDecrementExpression));

    public static bool IsNamed(ITypeSymbol? type, string metadataName) =>
        type is INamedTypeSymbol named && string.Equals(FullName(named), metadataName, StringComparison.Ordinal);

    public static bool IsOrDerivesFrom(ITypeSymbol? type, string metadataName)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (IsNamed(current, metadataName))
                return true;
        }

        return type?.AllInterfaces.Any(contract => IsNamed(contract, metadataName)) is true;
    }

    public static string FullName(INamedTypeSymbol type) => type.ContainingType is { } outer
        ? FullName(outer) + "+" + type.MetadataName
        : type.ContainingNamespace is { IsGlobalNamespace: false } space
            ? space.ToDisplayString() + "." + type.MetadataName
            : type.MetadataName;

    public static string Shown(SyntaxNode node)
    {
        var text = node.ToString();
        var line = text.AsSpan().IndexOfAny('\r', '\n');
        var length = Math.Min(line < 0 ? text.Length : line, ShownLength);

        return length == text.Length ? text : string.Concat(text.AsSpan(0, length), "...");
    }

    private const int ShownLength = 80;

    private static bool IsTranslated(SyntaxNode ancestor, RuleContext context) => ancestor switch
    {
        LambdaExpressionSyntax lambda => IsNamed((context.ConvertedTypeOf(lambda) as INamedTypeSymbol)?.OriginalDefinition, "System.Linq.Expressions.Expression`1"),
        QueryExpressionSyntax query => IsOrDerivesFrom(context.TypeOf(query.FromClause.Expression), "System.Linq.IQueryable"),
        _ => false,
    };
}
