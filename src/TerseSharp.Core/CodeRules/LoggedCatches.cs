using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoggedCatches
{
    private static readonly FrozenSet<string> Failures = FrozenSet.Create(StringComparer.Ordinal, "LogError", "LogWarning", "LogCritical");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Lost),
    ];

    private static ImmutableArray<RuleHit> Lost(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !Failures.Contains(CallSyntax.NameOf(call.Expression)))
            return [];

        if (Catching(call) is not { } clause || KeepsCause(clause))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return context.SymbolOf(call) is IMethodSymbol method && Drops(method) && !IsCancellation(clause, context)
            ? [new(CallSyntax.TextOf(call.Expression) + " reports a failure without its exception", Passed(call, method, clause))]
            : [];
    }

    private static CatchClauseSyntax? Catching(InvocationExpressionSyntax call) =>
        ExceptionSyntax.Around(call).OfType<CatchClauseSyntax>().FirstOrDefault(clause => clause.Block.Span.Contains(call.Span));

    private static bool KeepsCause(CatchClauseSyntax clause) =>
        clause.Block.DescendantNodes().Any(node => node is ThrowStatementSyntax { Expression: null } || IsWhole(node, clause));

    private static bool IsWhole(SyntaxNode node, CatchClauseSyntax clause) =>
        node is IdentifierNameSyntax { Parent: not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetType" } } use
        && string.Equals(use.Identifier.ValueText, clause.Declaration?.Identifier.ValueText, StringComparison.Ordinal)
        && !LostCauseShape.IsPlainRead(use);

    private static bool Drops(IMethodSymbol method) =>
        RuleGuards.IsNamed(method.ContainingType, "Microsoft.Extensions.Logging.LoggerExtensions")
        && !method.Parameters.Any(static parameter => RuleGuards.IsNamed(parameter.Type, ExceptionSyntax.Root));

    private static bool IsCancellation(CatchClauseSyntax clause, RuleContext context) =>
        clause.Declaration is { } declared && RuleGuards.IsOrDerivesFrom(context.TypeOf(declared.Type), "System.OperationCanceledException");

    private static string Passed(InvocationExpressionSyntax call, IMethodSymbol method, CatchClauseSyntax clause)
    {
        var caught = clause.Declaration?.Identifier.ValueText is { Length: > 0 } name ? name : null;
        var before = method.Parameters.TakeWhile(static parameter => parameter.Name is not "message").Count();
        var given = call.ArgumentList.Arguments.Select(static argument => RuleGuards.Shown(argument)).ToArray();
        string[] arguments = [.. given.Take(before), caught ?? "exception", .. given.Skip(before)];

        return (caught is null ? "name the caught exception and call " : "") + CallSyntax.TextOf(call.Expression) + "(" + string.Join(", ", arguments) + ")";
    }
}
