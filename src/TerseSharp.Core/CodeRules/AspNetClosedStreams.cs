using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetClosedStreams
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.ReturnStatement], Returned)];

    private static ImmutableArray<RuleHit> Returned(SyntaxNode node, RuleContext context)
    {
        if (node is not ReturnStatementSyntax { Expression: { } result } || Sent(result) is not { Arguments: [{ Expression: IdentifierNameSyntax stream }, ..] })
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return IsClosed(stream, context) && AspNetTypes.IsResult(context.TypeOf(result))
            ? [new(stream.Identifier.ValueText + " is closed when the method returns, before the response is written", "drop the using of " + stream.Identifier.ValueText + ", the result closes it once it is sent")]
            : [];
    }

    private static ArgumentListSyntax? Sent(ExpressionSyntax result) => result switch
    {
        InvocationExpressionSyntax call when CallSyntax.NameOf(call.Expression) is "File" or "Stream" => call.ArgumentList,
        ObjectCreationExpressionSyntax created when LifetimeScope.TypeName(created.Type) is "FileStreamResult" => created.ArgumentList,
        _ => null,
    };

    private static bool IsClosed(IdentifierNameSyntax stream, RuleContext context) =>
        context.SymbolOf(stream) is ILocalSymbol { IsUsing: true } local && RuleGuards.IsOrDerivesFrom(local.Type, "System.IO.Stream");
}
