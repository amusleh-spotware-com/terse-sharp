using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextWalks
{
    private static readonly FrozenSet<string> Walks =
        FrozenSet.Create(StringComparer.Ordinal, "Select", "SelectMany", "Where", "ConvertAll", "Aggregate");

    public static InvocationExpressionSyntax? Find(IParameterSymbol item, RuleContext context)
    {
        var lambda = item.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.Token).FirstAncestorOrSelf<LambdaExpressionSyntax>();

        return lambda?.Parent?.Parent?.Parent is InvocationExpressionSyntax call && Walks.Contains(CallSyntax.NameOf(call.Expression)) ? call : null;
    }

    public static ExpressionSyntax? LoopSource(ILocalSymbol local, RuleContext context) =>
        (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.Token) as ForEachStatementSyntax)?.Expression;
}
