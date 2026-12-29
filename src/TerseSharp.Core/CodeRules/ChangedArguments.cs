using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ChangedArguments
{
    private static readonly FrozenSet<string> Adding = new[] { "Add", "AddRange", "TryAdd", "Insert", "InsertRange", "UnionWith", "Enqueue", "Push" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Changing = new[] { "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "Clear", "Sort", "Reverse", "ExceptWith", "IntersectWith" }.ToFrozenSet(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.Parameter], Judge),
    ];

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ParameterSyntax parameter || ParameterScope.MethodBody(parameter) is not { } scope)
            return [];

        if (scope.DescendantNodes().OfType<InvocationExpressionSyntax>().FirstOrDefault(call => IsChange(call, parameter, context)) is not { } first)
            return [];

        if (context.Model is not null && !IsOwnCollection(parameter, context))
            return [];

        var verb = CallSyntax.NameOf(first.Expression);
        var name = parameter.Identifier.ValueText;

        return [new("calls " + verb + " on the argument " + name, Adding.Contains(verb) ? "return the new items and let the caller add them" : "return a new collection and leave " + name + " as it was") { At = first }];
    }

    private static bool IsChange(InvocationExpressionSyntax call, ParameterSyntax parameter, RuleContext context) =>
        IsVerb(CallSyntax.NameOf(call.Expression))
        && ParameterScope.Names(CallSyntax.ReceiverOf(call.Expression), parameter, context)
        && context.SymbolOf(call) is not IMethodSymbol { ReducedFrom: not null };

    private static bool IsVerb(string name) => Adding.Contains(name) || Changing.Contains(name);

    private static bool IsOwnCollection(ParameterSyntax parameter, RuleContext context) =>
        context.DeclaredBy(parameter) is IParameterSymbol { Type: INamedTypeSymbol type, ContainingSymbol: var method }
        && string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Collections.Generic", StringComparison.Ordinal)
        && !MemberContracts.IsFixed(method);
}
