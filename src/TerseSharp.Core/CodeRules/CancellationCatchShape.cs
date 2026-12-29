using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CancellationCatchShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionShape, [SyntaxKind.CatchClause], Caught),
    ];

    private static ImmutableArray<RuleHit> Caught(SyntaxNode node, RuleContext context)
    {
        if (node is not CatchClauseSyntax { Filter: null, Parent: TryStatementSyntax guard } clause)
            return [];

        if (!ExceptionSyntax.CatchesAll(clause, context) || IsCaughtBefore(guard) || LetsThrough(clause))
            return [];

        return TokenOf(guard, context) is { } token && CancellationReaction.Describe(clause, guard, token) is { } reaction
            ? [new(CatchAllShape.Head(clause) + " " + reaction + " the cancellation of " + token, Filtered(clause, token, context))]
            : [];
    }

    private static bool IsCaughtBefore(TryStatementSyntax guard) => guard.Catches
        .SelectMany(static other => other.ChildNodes())
        .Where(static part => part is not BlockSyntax)
        .SelectMany(static part => part.DescendantNodes())
        .OfType<IdentifierNameSyntax>()
        .Any(static name => IsCancellation(name.Identifier.ValueText));

    private static bool LetsThrough(CatchClauseSyntax clause) => clause.Block.DescendantNodes().Any(static node => node switch
    {
        ThrowStatementSyntax { Expression: null } => true,
        IdentifierNameSyntax { Identifier.ValueText: var name } => name is "Throw" || IsCancellation(name),
        _ => false,
    });

    private static bool IsCancellation(string name) => name is "OperationCanceledException" or "TaskCanceledException";

    private static string? TokenOf(TryStatementSyntax guard, RuleContext context) => guard.Ancestors()
        .SelectMany(static ancestor => Parameters(ancestor))
        .Where(parameter => parameter.Type is { } type && ExceptionSyntax.Names(type, "System.Threading.CancellationToken", context))
        .Select(static parameter => parameter.Identifier.ValueText)
        .FirstOrDefault(token => Observes(guard.Block, token));

    private static SeparatedSyntaxList<ParameterSyntax> Parameters(SyntaxNode function) => function switch
    {
        BaseMethodDeclarationSyntax method => method.ParameterList.Parameters,
        LocalFunctionStatementSyntax local => local.ParameterList.Parameters,
        ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters,
        _ => default,
    };

    private static bool Observes(BlockSyntax block, string token) => block
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(name => string.Equals(name.Identifier.ValueText, token, StringComparison.Ordinal)
            && name.Parent is ArgumentSyntax or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ThrowIfCancellationRequested" });

    private static string Filtered(CatchClauseSyntax clause, string token, RuleContext context)
    {
        var name = clause.Declaration?.Identifier.ValueText is { Length: > 0 } declared ? declared : "error";
        var test = context.Compiles(LanguageFeature.RelationalPattern)
            ? name + " is not OperationCanceledException"
            : "!(" + name + " is OperationCanceledException)";

        return "catch (Exception " + name + ") when (" + test + " || !" + token + ".IsCancellationRequested)";
    }
}
