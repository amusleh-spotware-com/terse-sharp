using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetDroppedWork
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.ExpressionStatement], Started)];

    private static ImmutableArray<RuleHit> Started(SyntaxNode node, RuleContext context)
    {
        if (Dropped(node) is not { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Run" }, ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax work }, ..] } call)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return TaskTypes.IsTask(context.SymbolOf(call)?.ContainingType) && Captured(work, context) is { } used
            ? [new(used.Identifier.ValueText + " is used in a Task.Run nobody awaits, after its request may have ended", Repair(used, context)) { At = used }]
            : [];
    }

    private static InvocationExpressionSyntax? Dropped(SyntaxNode node) => node switch
    {
        ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } => call,
        ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" }, Right: InvocationExpressionSyntax call } } => call,
        _ => null,
    };

    private static IdentifierNameSyntax? Captured(AnonymousFunctionExpressionSyntax work, RuleContext context) => work
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Where(IsOwnName)
        .FirstOrDefault(name => context.SymbolOf(name) is { } symbol && !IsDeclaredWithin(symbol, work) && IsOfRequest(name, symbol, context));

    private static bool IsOwnName(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == name || access.Expression is ThisExpressionSyntax,
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } assignment => assignment.Left != name,
        _ => true,
    };

    private static bool IsDeclaredWithin(ISymbol symbol, SyntaxNode work) =>
        symbol.DeclaringSyntaxReferences.Any(declared => declared.SyntaxTree == work.SyntaxTree && work.Span.Contains(declared.Span));

    private static bool IsOfRequest(IdentifierNameSyntax name, ISymbol symbol, RuleContext context) => symbol switch
    {
        ILocalSymbol => IsRequest(name, context),
        IParameterSymbol or IFieldSymbol or IPropertySymbol => IsRequest(name, context) || IsContextOfRequest(name, symbol, context),
        _ => false,
    };

    private static bool IsRequest(IdentifierNameSyntax name, RuleContext context) =>
        AspNetTypes.IsAny(context.TypeOf(name), AspNetTypes.HttpContext, AspNetTypes.HttpRequest, AspNetTypes.HttpResponse);

    private static bool IsContextOfRequest(IdentifierNameSyntax name, ISymbol symbol, RuleContext context) =>
        IsDatabase(name, context) && context.References(AspNetTypes.HttpContext) && !RuleGuards.IsOrDerivesFrom(symbol.ContainingType, AspNetTypes.HostedService);

    private static bool IsDatabase(IdentifierNameSyntax name, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.TypeOf(name), SharedContexts.DbContext);

    private static string Repair(IdentifierNameSyntax used, RuleContext context) => IsDatabase(used, context)
        ? "create a scope from IServiceScopeFactory inside the work and resolve " + context.TypeOf(used)?.Name + " there"
        : "copy what the work needs from " + used.Identifier.ValueText + " into locals before Task.Run";
}
