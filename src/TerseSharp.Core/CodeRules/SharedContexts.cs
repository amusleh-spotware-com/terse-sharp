using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SharedContexts
{
    public const string DbContext = "Microsoft.EntityFrameworkCore.DbContext";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Raced),
    ];

    private static ImmutableArray<RuleHit> Raced(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WhenAll" } } call)
            return [];

        var started = Started(call).ToArray();

        if (started.Length < 2)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return TaskTypes.IsTask(context.SymbolOf(call)?.ContainingType) && Shared([.. started.Select(work => ContextOf(work, context)).OfType<ExpressionSyntax>()]) is { } shared
            ? [new(RuleGuards.Shown(shared) + " runs several calls at once, and a DbContext serves one at a time", "await the calls one after the other, or give each its own context from an IDbContextFactory")]
            : [];
    }

    private static ExpressionSyntax? Shared(ImmutableArray<ExpressionSyntax> contexts) =>
        contexts.FirstOrDefault(first => contexts.Count(other => ValueShapes.Same(first, other)) > 1);

    private static IEnumerable<ExpressionSyntax> Started(InvocationExpressionSyntax call) => Listed(call).Select(static work =>
        work is IdentifierNameSyntax name && LocalOrigins.DeclaredOnce(name)?.Initializer is { } start ? start.Value : work);

    private static IEnumerable<ExpressionSyntax> Listed(InvocationExpressionSyntax call) => call.ArgumentList.Arguments switch
    {
        [{ Expression: CollectionExpressionSyntax list }] => list.Elements.OfType<ExpressionElementSyntax>().Select(static element => element.Expression),
        [{ Expression: ImplicitArrayCreationExpressionSyntax array }] => array.Initializer.Expressions,
        [{ Expression: ArrayCreationExpressionSyntax { Initializer: { } initial } }] => initial.Expressions,
        var arguments => arguments.Select(static argument => argument.Expression),
    };

    private static ExpressionSyntax? ContextOf(ExpressionSyntax work, RuleContext context)
    {
        var current = work;

        while (current is not null && !RuleGuards.IsOrDerivesFrom(context.TypeOf(current), DbContext))
            current = Inner(current);

        return current is not null && RuleGuards.IsRepeatable(current) ? current : null;
    }

    private static ExpressionSyntax? Inner(ExpressionSyntax link) => link switch
    {
        InvocationExpressionSyntax call => call.Expression,
        MemberAccessExpressionSyntax access => access.Expression,
        ParenthesizedExpressionSyntax wrapped => wrapped.Expression,
        _ => null,
    };
}
