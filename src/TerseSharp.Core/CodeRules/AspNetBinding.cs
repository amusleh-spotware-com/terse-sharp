using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetBinding
{
    private static readonly ImmutableArray<string> InputNames = ["Query", "Filter", "Request", "Parameters", "Criteria", "Search", "Paging"];

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Mapped)];

    private static ImmutableArray<RuleHit> Mapped(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [_, { Expression: var handler }] } call || CallSyntax.NameOf(call.Expression) is not "MapGet")
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return AspNetTypes.IsDeclaredIn(context.SymbolOf(call), AspNetTypes.Builders) && HandlerOf(handler, context)?.Parameters.FirstOrDefault(IsUnbound) is { } input
            ? [new("MapGet would read " + input.Name + ", a " + input.Type.Name + ", from the body, so the application fails when it builds the endpoint", "[AsParameters] " + input.Type.Name + " " + input.Name) { Advisory = true }]
            : [];
    }

    private static IMethodSymbol? HandlerOf(ExpressionSyntax handler, RuleContext context) =>
        context.SymbolOf(handler) as IMethodSymbol ?? (context.Model.GetMemberGroup(handler, context.Token) is [IMethodSymbol only] ? only : null);

    private static bool IsUnbound(IParameterSymbol parameter) =>
        parameter.Type is INamedTypeSymbol { IsRecord: true } type && parameter.GetAttributes().IsEmpty && IsPlainInput(type);

    private static bool IsPlainInput(INamedTypeSymbol type) =>
        !type.DeclaringSyntaxReferences.IsEmpty && !BindsItself(type) && InputNames.Any(name => type.Name.EndsWith(name, StringComparison.Ordinal));

    private static bool BindsItself(INamedTypeSymbol type) =>
        !type.GetMembers("TryParse").IsEmpty || !type.GetMembers("BindAsync").IsEmpty || type.AllInterfaces.Any(static contract => contract.Name is "IParsable" or "IBindableFromHttpContext");
}
