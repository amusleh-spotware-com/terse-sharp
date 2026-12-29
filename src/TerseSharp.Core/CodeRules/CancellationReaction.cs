using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CancellationReaction
{
    public static string? Describe(CatchClauseSyntax clause, TryStatementSyntax guard, string token) => clause switch
    {
        _ when ExceptionSyntax.Mentions(clause.Block, token) => null,
        _ when ExceptionSyntax.Throws(clause) => "wraps",
        _ when IsSeenAgain(guard, token) => null,
        _ when Logs(clause) => "logs",
        _ when StaysInLoop(clause, guard) => "continues the loop after",
        _ => null,
    };

    private static bool IsSeenAgain(TryStatementSyntax guard, string token)
    {
        var around = ExceptionSyntax.Around(guard).ToArray();
        var start = around.LastOrDefault(IsLoop)?.SpanStart ?? guard.Span.End;
        var body = around is [.., var outermost] ? outermost : guard;

        return body.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(name => name.SpanStart >= start && !guard.Span.Contains(name.Span))
            .Any(name => string.Equals(name.Identifier.ValueText, token, StringComparison.Ordinal));
    }

    private static bool Logs(CatchClauseSyntax clause) => ExceptionSyntax.Within(clause.Block)
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => call.Expression is MemberAccessExpressionSyntax access && (IsLogMethod(access) || IsLogger(access)));

    private static bool IsLogMethod(MemberAccessExpressionSyntax access) => access.Name.Identifier.ValueText
        is "Log" or "LogTrace" or "LogDebug" or "LogInformation" or "LogWarning" or "LogError" or "LogCritical";

    private static bool IsLogger(MemberAccessExpressionSyntax access)
    {
        var receiver = access.Expression.GetLastToken().ValueText.AsSpan().TrimStart('_');

        return receiver.Equals("log", StringComparison.OrdinalIgnoreCase) || receiver.Equals("logger", StringComparison.OrdinalIgnoreCase);
    }

    private static bool StaysInLoop(CatchClauseSyntax clause, TryStatementSyntax guard) =>
        clause.Block.Statements is not ([] or [.., ReturnStatementSyntax or BreakStatementSyntax])
        && ExceptionSyntax.Around(guard).Any(IsLoop);

    private static bool IsLoop(SyntaxNode node) =>
        node is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax;
}
