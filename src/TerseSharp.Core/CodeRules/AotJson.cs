using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotJson
{
    private static readonly FrozenSet<string> Calls = FrozenSet.Create(
        StringComparer.Ordinal,
        "Serialize",
        "SerializeAsync",
        "SerializeToUtf8Bytes",
        "SerializeToNode",
        "SerializeToElement",
        "SerializeToDocument",
        "Deserialize",
        "DeserializeAsync");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AotSafety, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: { Count: >= 3 } given } call || !Calls.Contains(CallSyntax.NameOf(call.Expression)))
            return [];

        if (given.Select(static argument => argument.Expression).OfType<TypeOfExpressionSyntax>().FirstOrDefault() is not { Type: var named } || !AotScope.Modes(context).Any)
            return [];

        return context.Model is null ? [CallSyntax.Candidate] : Missing(given, named, context);
    }

    private static ImmutableArray<RuleHit> Missing(SeparatedSyntaxList<ArgumentSyntax> given, TypeSyntax named, RuleContext context)
    {
        var holder = given
            .Select(argument => context.TypeOf(argument.Expression))
            .OfType<INamedTypeSymbol>()
            .FirstOrDefault(static type => RuleGuards.IsOrDerivesFrom(type, "System.Text.Json.Serialization.JsonSerializerContext"));

        if (holder is null || context.TypeOf(named) is not { } wanted || JsonContextTypes.MayHold(holder, wanted))
            return [];

        return [new(holder.Name + " does not hold " + named + ", so this call throws", "[JsonSerializable(typeof(" + named + "))] above class " + holder.Name)];
    }
}
