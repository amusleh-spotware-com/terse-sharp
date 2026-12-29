using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EventLambdaShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EventLambda, [SyntaxKind.SubtractAssignmentExpression], Unsubscribed),
        new(PolicyRule.EventLambda, [SyntaxKind.AddAssignmentExpression], Subscribed),
    ];

    private static ImmutableArray<RuleHit> Unsubscribed(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax change || !IsLambda(change.Right))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(change.Left) is IEventSymbol raised
            ? [new("unsubscribes a new lambda from " + raised.Name + ", which removes nothing", "subscribe a named method, then write " + Shown(change, "-=", raised))]
            : [];
    }

    private static ImmutableArray<RuleHit> Subscribed(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax change || !IsLambda(change.Right) || IsProgram(change))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(change.Left) is IEventSymbol raised && !context.IsTest && !EndsWithPublisher(change.Left, raised, context)
            ? [new("subscribes a lambda to " + raised.Name + ", which nothing can unsubscribe", "move it to a method, write " + Shown(change, "+=", raised) + " and " + Shown(change, "-=", raised) + " where this object ends") { Advisory = true }]
            : [];
    }

    private static string Shown(AssignmentExpressionSyntax change, string sign, IEventSymbol raised) =>
        RuleGuards.Shown(change.Left) + " " + sign + " On" + raised.Name;

    private static bool IsLambda(ExpressionSyntax handler) => handler switch
    {
        AnonymousFunctionExpressionSyntax => true,
        ParenthesizedExpressionSyntax wrapped => IsLambda(wrapped.Expression),
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var only] } => IsLambda(only.Expression),
        _ => false,
    };

    private static bool IsProgram(SyntaxNode node) =>
        node.Ancestors().Any(static ancestor => ancestor is GlobalStatementSyntax or MethodDeclarationSyntax { Identifier.ValueText: "Main" });

    private static bool EndsWithPublisher(ExpressionSyntax left, IEventSymbol raised, RuleContext context) => CallSyntax.ReceiverOf(left) switch
    {
        null or ThisExpressionSyntax or BaseExpressionSyntax => !raised.IsStatic,
        var publisher => context.SymbolOf(publisher) is ILocalSymbol local && IsCreatedHere(local, context),
    };

    private static bool IsCreatedHere(ILocalSymbol local, RuleContext context) => local.DeclaringSyntaxReferences
        .Any(reference => reference.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: BaseObjectCreationExpressionSyntax });
}
