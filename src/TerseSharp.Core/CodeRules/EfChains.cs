using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfChains
{
    private const int LongestChain = 40;

    public static ExpressionSyntax? RootOf(ExpressionSyntax source, RuleContext context)
    {
        var current = source;

        for (var step = 0; current is not null && step < LongestChain; step++)
        {
            var type = context.TypeOf(current);

            if (RuleGuards.IsOrDerivesFrom(type, EfNames.DbSet))
                return current;

            current = RuleGuards.IsOrDerivesFrom(type, EfNames.Queryable) ? Previous(current, context) : null;
        }

        return null;
    }

    public static ExpressionSyntax? StartOf(ILocalSymbol? local, RuleContext context) =>
        local is { DeclaringSyntaxReferences: [var declared] } && declared.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: var value }
            ? value
            : null;

    private static ExpressionSyntax? Previous(ExpressionSyntax link, RuleContext context) => link switch
    {
        ParenthesizedExpressionSyntax wrapped => wrapped.Expression,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access.Expression,
        IdentifierNameSyntax name => StartOf(context.SymbolOf(name) as ILocalSymbol, context),
        _ => null,
    };
}
