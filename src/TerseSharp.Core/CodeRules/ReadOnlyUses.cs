using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ReadOnlyUses
{
    private static readonly FrozenSet<string> Views = new[] { "IEnumerable`1", "IEnumerable", "IReadOnlyCollection`1", "IReadOnlyList`1", "IReadOnlyDictionary`2", "IReadOnlySet`1" }.ToFrozenSet(StringComparer.Ordinal);

    public static bool Only(SyntaxNode scope, ParameterSyntax parameter, RuleContext context) => LifetimeScope
        .Named([scope], parameter.Identifier.ValueText)
        .Where(reference => ParameterScope.Names(reference, parameter, context))
        .All(reference => IsRead(reference, context));

    private static bool IsRead(IdentifierNameSyntax reference, RuleContext context) => reference.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == reference => IsReadingMember(access, context),
        ElementAccessExpressionSyntax element => IsPlainIndex(element) && !IsWritten(element),
        CommonForEachStatementSyntax or IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax or UnaryPatternSyntax } => true,
        _ => context.ConvertedTypeOf(reference) is { } target && (target.SpecialType is SpecialType.System_Object || IsView(target)),
    };

    private static bool IsReadingMember(MemberAccessExpressionSyntax access, RuleContext context) =>
        access.Name.Identifier.ValueText is "Count" or "ContainsKey" or "TryGetValue"
            ? context.SymbolOf(access) is not IMethodSymbol { ReducedFrom: not null }
            : context.SymbolOf(access) is IMethodSymbol { ReducedFrom.Parameters: [{ Type: var receiver }, ..] } && IsView(receiver);

    private static bool IsPlainIndex(ElementAccessExpressionSyntax element) =>
        element.ArgumentList.Arguments is [{ Expression: not RangeExpressionSyntax } index] && !index.Expression.IsKind(SyntaxKind.IndexExpression);

    private static bool IsWritten(ElementAccessExpressionSyntax element) =>
        element.Parent is { } parent && (NameWrites.TargetOf(parent) ?? NameWrites.HandedBy(parent)) == element;

    private static bool IsView(ITypeSymbol type) => type.TypeKind is TypeKind.Interface && Views.Contains(type.MetadataName);
}
