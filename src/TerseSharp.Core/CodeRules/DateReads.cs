using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateReads
{
    private static readonly FrozenSet<string> Dates = FrozenSet.Create(StringComparer.Ordinal, "System.DateTime", "System.DateTimeOffset", "System.DateOnly");

    public static bool IsDate(ITypeSymbol? type) => type is INamedTypeSymbol named && Dates.Contains(RuleGuards.FullName(named));

    public static bool IsDateTime(ITypeSymbol? type) => type is { SpecialType: SpecialType.System_DateTime };

    public static ITypeSymbol? Unwrapped(ITypeSymbol? type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } ? inner : type;

    public static bool OnDate(SyntaxNode node, RuleContext context) =>
        context.Model is null || IsDate(context.SymbolOf(node)?.ContainingType);

    public static MemberAccessExpressionSyntax? Property(ExpressionSyntax expression, string name, RuleContext context) =>
        Bare(expression) is MemberAccessExpressionSyntax access && IsCalled(access, name) && OnDate(access, context) ? access : null;

    public static ExpressionSyntax Bare(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax inner => Bare(inner.Expression),
        CastExpressionSyntax cast => Bare(cast.Expression),
        _ => expression,
    };

    public static ExpressionSyntax Origin(ExpressionSyntax expression, RuleContext context)
    {
        var bare = Bare(expression);

        return Initializer(bare, context) is { } value ? Bare(value) : bare;
    }

    public static string Named(ExpressionSyntax expression, string fallback) =>
        expression is IdentifierNameSyntax or MemberAccessExpressionSyntax && RuleGuards.IsRepeatable(expression) ? RuleGuards.Shown(expression) : fallback;

    private static bool IsCalled(MemberAccessExpressionSyntax access, string name) =>
        string.Equals(access.Name.Identifier.ValueText, name, StringComparison.Ordinal);

    private static ExpressionSyntax? Initializer(ExpressionSyntax expression, RuleContext context) =>
        expression is IdentifierNameSyntax
        && context.SymbolOf(expression) is ILocalSymbol { DeclaringSyntaxReferences: [var place, ..] }
        && place.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: { } value }
            ? value
            : null;
}
