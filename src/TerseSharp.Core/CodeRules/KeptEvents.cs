using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record EventSubscription(AssignmentExpressionSyntax Added, IEventSymbol Raised, ImmutableArray<AssignmentExpressionSyntax> Removals)
{
    public string Source => RuleGuards.Shown(Added.Left);

    public string? Handler => LifetimeHandlers.HandlerName(Added.Right);

    public string Remove => Source + " -= " + (Handler ?? "On" + Raised.Name);
}

internal static class KeptEvents
{
    private const string InDispose = "in Dispose: ";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.KeptAlive, [SyntaxKind.AddAssignmentExpression], Added)];

    private static ImmutableArray<RuleHit> Added(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Parent: ExpressionStatementSyntax or ArrowExpressionClauseSyntax or LambdaExpressionSyntax } added || added.Right is LiteralExpressionSyntax || LifetimeScope.Owner(added) is not { } owner)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return Subscribed(added, owner, context) is { } subscription && Judged(subscription, owner, context) is { } hit ? [hit] : [];
    }

    private static EventSubscription? Subscribed(AssignmentExpressionSyntax added, TypeDeclarationSyntax owner, RuleContext context)
    {
        if (context.SymbolOf(added.Left) is not IEventSymbol raised || !LifetimeHandlers.KeepsOwner(added.Right, context))
            return null;

        return IsOwn(added.Left, raised, owner, context) || LifetimeOwners.IsApplicationLifetime(owner, context)
            ? null
            : new(added, raised, Removals(added, raised, owner, context));
    }

    private static bool IsOwn(ExpressionSyntax source, IEventSymbol raised, TypeDeclarationSyntax owner, RuleContext context) => source switch
    {
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } or IdentifierNameSyntax => true,
        _ => raised.IsStatic && LifetimeValues.IsSelf(context.DeclaredBy(owner) as ITypeSymbol, raised.ContainingType),
    };

    private static ImmutableArray<AssignmentExpressionSyntax> Removals(AssignmentExpressionSyntax added, IEventSymbol raised, TypeDeclarationSyntax owner, RuleContext context) =>
    [
        .. LifetimeScope.Parts(owner, context)
            .SelectMany(static part => part.DescendantNodes())
            .OfType<AssignmentExpressionSyntax>()
            .Where(removed => removed.IsKind(SyntaxKind.SubtractAssignmentExpression))
            .Where(removed => LifetimeHandlers.HandlerName(removed.Left) == raised.Name)
            .Where(removed => LifetimeHandlers.HandlerName(removed.Right) == LifetimeHandlers.HandlerName(added.Right)),
    ];

    private static RuleHit? Judged(EventSubscription subscription, TypeDeclarationSyntax owner, RuleContext context) => subscription switch
    {
        { Handler: not null, Removals: [] } when LifetimeOwners.Teardown(subscription.Added) is { } method => new("subscribes to " + subscription.Source + " inside " + method, subscription.Remove),
        { Raised.IsStatic: true } => Static(subscription),
        { Removals: [] } when LifetimeOwners.HasEnd(owner, context) && IsOutlived(subscription.Added.Left, context) => new("never removes its handler from " + subscription.Source + ", which can outlive this object", InDispose + subscription.Remove) { Advisory = true },
        _ => null,
    };

    private static RuleHit? Static(EventSubscription subscription) => subscription switch
    {
        { Raised.Name: "CancelKeyPress" or "UnobservedTaskException" } => null,
        { Removals: [] } => new("the static event " + subscription.Source + " keeps this object alive, nothing removes the handler", InDispose + subscription.Remove),
        _ when subscription.Removals.All(static removed => removed.Ancestors().OfType<DestructorDeclarationSyntax>().Any()) => new("only the finalizer removes the handler of the static event " + subscription.Source + ", and it cannot run while the event holds this object", InDispose + subscription.Remove),
        _ => null,
    };

    private static bool IsOutlived(ExpressionSyntax source, RuleContext context) =>
        source is MemberAccessExpressionSyntax access
        && !access.DescendantNodes().OfType<InvocationExpressionSyntax>().Any()
        && LifetimeSources.IsReceived(access.Expression, context);
}
