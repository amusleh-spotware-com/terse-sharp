using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfPropertyChain
{
    public static bool Stands(InvocationExpressionSyntax call, params ReadOnlySpan<string> excuses)
    {
        var outer = call.AncestorsAndSelf().TakeWhile(static node => node is InvocationExpressionSyntax or MemberAccessExpressionSyntax).Last();
        var names = Links(outer).Select(static link => link.Name.Identifier.ValueText).ToArray();

        return IsWhole(outer) && PropertyOf(call) is not null && !names.AsSpan().ContainsAny(excuses);
    }

    public static ITypeSymbol? StoredType(MemberAccessExpressionSyntax access, RuleContext context) =>
        context.TypeOf(access.Expression) is INamedTypeSymbol { TypeArguments: [var stored] } builder
        && RuleGuards.IsOrDerivesFrom(builder, "Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder`1")
            ? stored
            : null;

    public static string NameOf(InvocationExpressionSyntax call) => Argument(call) switch
    {
        LiteralExpressionSyntax literal => literal.Token.ValueText,
        { } chosen when LambdaParts.From(chosen)?.Body is MemberAccessExpressionSyntax read => read.Name.Identifier.ValueText,
        _ => "the property",
    };

    public static IPropertySymbol? SymbolOf(InvocationExpressionSyntax call, RuleContext context) =>
        Argument(call) is { } chosen && LambdaParts.From(chosen) is { } parts ? context.SymbolOf(parts.Body) as IPropertySymbol : null;

    private static bool IsWhole(SyntaxNode outer) =>
        outer.Parent is ExpressionStatementSyntax or ArrowExpressionClauseSyntax or LambdaExpressionSyntax;

    private static ExpressionSyntax? Argument(InvocationExpressionSyntax call) =>
        PropertyOf(call) is { ArgumentList.Arguments: [var chosen, ..] } ? chosen.Expression : null;

    private static InvocationExpressionSyntax? PropertyOf(InvocationExpressionSyntax call) =>
        Links(call).FirstOrDefault(static link => link.Name.Identifier.ValueText is "Property")?.Parent as InvocationExpressionSyntax;

    private static IEnumerable<MemberAccessExpressionSyntax> Links(SyntaxNode outer)
    {
        for (var current = outer; current is not null; current = Inner(current))
        {
            if (current is MemberAccessExpressionSyntax link)
                yield return link;
        }
    }

    private static ExpressionSyntax? Inner(SyntaxNode link) => link switch
    {
        InvocationExpressionSyntax call => call.Expression,
        MemberAccessExpressionSyntax access => access.Expression,
        _ => null,
    };
}
