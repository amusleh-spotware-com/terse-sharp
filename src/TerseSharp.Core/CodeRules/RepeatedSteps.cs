using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RepeatedSteps
{
    private const string First = "first";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax target, Right: InvocationExpressionSyntax step } || !StepsFrom(target, step) || LoopBody(node) is not { } body)
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(target, step, body, context));
    }

    private static bool StepsFrom(IdentifierNameSyntax target, InvocationExpressionSyntax step) =>
        MonthSteps.IsStep(step) && step.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax source } && SyntaxFactory.AreEquivalent(source, target);

    private static StatementSyntax? LoopBody(SyntaxNode node) => node.Ancestors()
        .TakeWhile(static outer => outer is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax))
        .Select(BodyOf)
        .FirstOrDefault(static body => body is not null);

    private static StatementSyntax? BodyOf(SyntaxNode node) => node switch
    {
        ForStatementSyntax loop => loop.Statement,
        WhileStatementSyntax loop => loop.Statement,
        DoStatementSyntax loop => loop.Statement,
        CommonForEachStatementSyntax loop => loop.Statement,
        _ => null,
    };

    private static RuleHit? Hit(IdentifierNameSyntax target, InvocationExpressionSyntax step, StatementSyntax body, RuleContext context)
    {
        if (!DateReads.OnDate(step, context) || IsSetElsewhere(target) || FirstDate(target, body, context) is not { } first)
            return null;

        var method = StringCalls.NameOf(step);

        return new($"repeats {method} on its own result in a loop, so a day cut once stays cut", $"count the steps from the first date: {first}.{method}({Distance(step)})") { Advisory = true };
    }

    private static bool IsSetElsewhere(IdentifierNameSyntax target) => DateScope.Around(target)
        .DescendantNodes()
        .OfType<AssignmentExpressionSyntax>()
        .Count(other => SyntaxFactory.AreEquivalent(other.Left, target)) > 1;

    private static string? FirstDate(IdentifierNameSyntax target, StatementSyntax body, RuleContext context) => context.SymbolOf(target) switch
    {
        IParameterSymbol => First,
        ILocalSymbol { DeclaringSyntaxReferences: [var place, ..] } => InitialDate(place.GetSyntax(context.Token), body, context),
        _ => null,
    };

    private static string? InitialDate(SyntaxNode declaration, StatementSyntax body, RuleContext context) =>
        declaration is VariableDeclaratorSyntax { Initializer.Value: { } value } && !body.Span.Contains(declaration.Span) && MayBeCut(value, context)
            ? DateReads.Named(value, First)
            : null;

    private static bool MayBeCut(ExpressionSyntax value, RuleContext context) =>
        DateReads.Origin(value, context) is not InvocationExpressionSyntax && !MonthSteps.KeepsItsDay(value, context);

    private static string Distance(InvocationExpressionSyntax step) => step.ArgumentList.Arguments[0].Expression switch
    {
        LiteralExpressionSyntax { Token.Value: 1 } => "step",
        LiteralExpressionSyntax many => RuleGuards.Shown(many) + " * step",
        _ => "total",
    };
}
