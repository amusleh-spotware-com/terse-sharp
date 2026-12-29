using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LostCauseShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionShape, [SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression], Lost),
    ];

    private static ImmutableArray<RuleHit> Lost(SyntaxNode node, RuleContext context)
    {
        if (ExceptionSyntax.Created(node) is not { } created || Enclosing(node) is not { } clause)
            return [];

        var caught = clause.Declaration?.Identifier.ValueText ?? "";

        if (HandsOn(created, caught, context))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return Taking(created, clause, context) is { } constructor
            ? [new("throws " + constructor.ContainingType.Name + " without the exception it caught", Advice(caught) + Signature(constructor))]
            : [];
    }

    private static CatchClauseSyntax? Enclosing(SyntaxNode node) =>
        ExceptionSyntax.Around(node).OfType<CatchClauseSyntax>().FirstOrDefault(clause => clause.Block.Span.Contains(node.Span));

    private static bool HandsOn(BaseObjectCreationExpressionSyntax created, string caught, RuleContext context) =>
        created.DescendantNodes().OfType<IdentifierNameSyntax>().Any(found => string.Equals(found.Identifier.ValueText, caught, StringComparison.Ordinal) && !IsPlainRead(found))
        || created.ArgumentList?.Arguments.Any(argument => RuleGuards.IsOrDerivesFrom(context.TypeOf(argument.Expression), ExceptionSyntax.Root)) is true;

    public static bool IsPlainRead(IdentifierNameSyntax caught) =>
        caught.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: not ("InnerException" or "InnerExceptions" or "StackTrace"), Parent: not InvocationExpressionSyntax } access
        && access.Expression == caught;

    private static IMethodSymbol? Taking(BaseObjectCreationExpressionSyntax created, CatchClauseSyntax clause, RuleContext context)
    {
        if (context.Model is not { } model || context.SymbolOf(created) is not IMethodSymbol used)
            return null;

        if (RuleGuards.IsOrDerivesFrom(used.ContainingType, "System.OperationCanceledException"))
            return null;

        var caught = clause.Declaration is { } declared ? context.TypeOf(declared.Type) : model.Compilation.GetTypeByMetadataName(ExceptionSyntax.Root);

        return used.ContainingType.InstanceConstructors
            .Where(candidate => model.IsAccessible(created.SpanStart, candidate) && Extends(candidate, used, caught))
            .MinBy(static candidate => candidate.Parameters.Length);
    }

    private static bool Extends(IMethodSymbol candidate, IMethodSymbol used, ITypeSymbol? caught)
    {
        var others = Others(candidate, caught);
        var asked = Others(used, caught);

        return others.Length < candidate.Parameters.Length
            && asked.Length <= others.Length
            && asked.All(type => others.Any(other => SymbolEqualityComparer.Default.Equals(other, type)));
    }

    private static ITypeSymbol[] Others(IMethodSymbol constructor, ITypeSymbol? caught) =>
        [.. constructor.Parameters.Select(static parameter => parameter.Type).Where(type => !Accepts(type, caught))];

    private static bool Accepts(ITypeSymbol parameter, ITypeSymbol? caught) =>
        RuleGuards.IsOrDerivesFrom(parameter, ExceptionSyntax.Root) && ExceptionSyntax.IsKindOf(caught, parameter);

    private static string Advice(string caught) => caught.Length is 0
        ? "name the caught exception and pass it to "
        : "pass " + caught + " to ";

    private static string Signature(IMethodSymbol constructor) =>
        constructor.ContainingType.Name + "(" + string.Join(", ", constructor.Parameters.Select(static parameter => parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))) + ")";
}
