using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TaskOrigin
{
    private const int MaxSteps = 8;

    public static ImmutableArray<ExpressionSyntax> StepsOf(ExpressionSyntax task, RuleContext context)
    {
        var steps = ImmutableArray.CreateBuilder<ExpressionSyntax>(MaxSteps);

        for (var current = task; current is not null && steps.Count < MaxSteps; current = SourceOf(current, context))
            steps.Add(current);

        return steps.ToImmutable();
    }

    public static bool IsFinished(ExpressionSyntax origin, RuleContext context) => origin switch
    {
        AwaitExpressionSyntax awaited => IsCallTo(CallSyntax.Unwrapped(awaited.Expression), "WhenAny"),
        InvocationExpressionSyntax => IsCallTo(origin, "WhenEach"),
        IdentifierNameSyntax => context.SymbolOf(origin) is IParameterSymbol parameter && DeclarationOf(parameter, context) is ParameterSyntax declared && IsCallback(declared),
        _ => false,
    };

    public static ExpressionSyntax? Introduced(IdentifierNameSyntax name, RuleContext context) => DeclarationOf(context.SymbolOf(name), context) switch
    {
        VariableDeclaratorSyntax { Initializer.Value: var value } => value,
        ForEachStatementSyntax loop => loop.Expression,
        FromClauseSyntax clause => clause.Expression,
        ParameterSyntax parameter when CallOf(parameter) is { } call => CallSyntax.ReceiverOf(call.Expression),
        _ => null,
    };

    private static ExpressionSyntax? SourceOf(ExpressionSyntax expression, RuleContext context) => expression switch
    {
        ParenthesizedExpressionSyntax wrapped => wrapped.Expression,
        PostfixUnaryExpressionSyntax certain => certain.Operand,
        ElementAccessExpressionSyntax element => element.Expression,
        MemberAccessExpressionSyntax { Expression: not ThisExpressionSyntax } access => access.Expression,
        InvocationExpressionSyntax call when context.SymbolOf(call) is IMethodSymbol { ContainingType.Name: "Enumerable" } => CallSyntax.ReceiverOf(call.Expression),
        IdentifierNameSyntax name => Introduced(name, context),
        _ => null,
    };

    private static SyntaxNode? DeclarationOf(ISymbol? symbol, RuleContext context) =>
        symbol?.DeclaringSyntaxReferences is [var reference, ..] ? reference.GetSyntax(context.Token) : null;

    private static InvocationExpressionSyntax? CallOf(ParameterSyntax parameter) =>
        parameter.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>() is { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } ? call : null;

    private static bool IsCallback(ParameterSyntax parameter) => CallOf(parameter) is { } call
        ? IsContinuation(call)
        : AsyncScope.NameOf(parameter.Parent?.Parent) is { } name && parameter.SyntaxTree.GetRoot()
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Any(other => IsContinuation(other) && other.ArgumentList.Arguments.Any(argument => CallSyntax.NameOf(argument.Expression) == name));

    private static bool IsContinuation(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "ContinueWith" or "ContinueWhenAll" or "ContinueWhenAny";

    private static bool IsCallTo(ExpressionSyntax expression, string name) =>
        expression is InvocationExpressionSyntax call && CallSyntax.NameOf(call.Expression) == name;

    public static bool Mentions(InvocationExpressionSyntax call, ImmutableArray<ExpressionSyntax> origins) =>
        call.DescendantNodes().Any(part => origins.Any(origin => Microsoft.CodeAnalysis.CSharp.SyntaxFactory.AreEquivalent(origin, part)));
}
