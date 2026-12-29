using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TaskLifetimeShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AsyncShape, [SyntaxKind.LocalDeclarationStatement, SyntaxKind.UsingStatement], DisposedTask),
        new(PolicyRule.AsyncShape, [SyntaxKind.ReturnStatement], EscapedTask),
    ];

    private static ImmutableArray<RuleHit> DisposedTask(SyntaxNode node, RuleContext context)
    {
        if (ResourceOf(node) is not { } resource || (context.Model is not null && !TaskTypes.IsTask(context.TypeOf(resource))))
            return [];

        var shown = RuleGuards.Shown(resource);

        return [new(string.Create(CultureInfo.InvariantCulture, $"using disposes the task {shown}, not its result"), "await " + OperandSyntax.Primary(resource)) { At = resource }];
    }

    private static ExpressionSyntax? ResourceOf(SyntaxNode node) => node is UsingStatementSyntax { Expression: { } expression }
        ? expression
        : DeclaredBy(node) is { Variables: [{ Initializer.Value: var value }, ..] } ? value : null;

    private static VariableDeclarationSyntax? DeclaredBy(SyntaxNode node) => node switch
    {
        LocalDeclarationStatementSyntax { UsingKeyword.RawKind: not 0 } local => local.Declaration,
        UsingStatementSyntax statement => statement.Declaration,
        _ => null,
    };

    private static ImmutableArray<RuleHit> EscapedTask(SyntaxNode node, RuleContext context)
    {
        if (node is not ReturnStatementSyntax { Expression: InvocationExpressionSyntax call } || AsyncScope.IsAsync(AsyncScope.FunctionOf(node)))
            return [];

        if (ResourcesAround(node).FirstOrDefault(resource => IsUsed(call, resource)) is not { } used)
            return [];

        if (context.Model is not null && !IsRunning(call, context))
            return [];

        var shown = RuleGuards.Shown(call);

        return [new(string.Create(CultureInfo.InvariantCulture, $"returns the task of {shown} and disposes {used} before it ends"), AsyncScope.AwaitFix(node, shown, context))];
    }

    private static bool IsRunning(InvocationExpressionSyntax call, RuleContext context) =>
        TaskTypes.IsWork(context.TypeOf(call)) && CallSyntax.NameOf(call.Expression) is not ("FromResult" or "FromException" or "FromCanceled");

    private static IEnumerable<string> ResourcesAround(SyntaxNode node) => node.Ancestors()
        .TakeWhile(static outer => !AsyncScope.IsFunction(outer))
        .SelectMany(outer => DeclarationsIn(outer, node))
        .SelectMany(static declaration => declaration.Variables)
        .Select(static variable => variable.Identifier.ValueText);

    private static IEnumerable<VariableDeclarationSyntax> DeclarationsIn(SyntaxNode outer, SyntaxNode node) => outer switch
    {
        UsingStatementSyntax { Declaration: { } declaration } => [declaration],
        BlockSyntax block => block.Statements.TakeWhile(statement => statement.Span.End <= node.SpanStart).Select(DeclaredBy).OfType<VariableDeclarationSyntax>(),
        _ => [],
    };

    private static bool IsUsed(InvocationExpressionSyntax call, string resource) =>
        IsResource(CallSyntax.ReceiverOf(call.Expression), resource)
            || call.ArgumentList.Arguments.Any(argument => IsResource(argument.Expression, resource) || IsTokenOf(argument.Expression, resource));

    private static bool IsTokenOf(ExpressionSyntax expression, string resource) =>
        expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Token" } access && IsResource(access.Expression, resource);

    private static bool IsResource(ExpressionSyntax? expression, string resource) =>
        expression is IdentifierNameSyntax name && name.Identifier.ValueText == resource;
}
