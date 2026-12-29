using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfDefaults
{
    private const string Sentinel = "HasSentinel";

    private static readonly FrozenSet<object> Zeroes = FrozenSet.Create<object>(false, 0, 0L, 0U, 0UL, 0M, 0D, 0F, (short)0, (ushort)0, (byte)0, (sbyte)0);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Replaced),
    ];

    private static ImmutableArray<RuleHit> Replaced(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasDefaultValue" } access, ArgumentList.Arguments: [var given, ..] } call || !EfPropertyChain.Stands(call, Sentinel, "ValueGeneratedNever", "HasField"))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (EfPropertyChain.StoredType(access, context) is not { } stored || !IsKeptPlain(call, context) || EfNames.IsGenerated(node))
            return [];

        var offers = Offers(context.TypeOf(access.Expression));

        return LosesZero(stored, offers) && ReplacesZero(given.Expression, context)
            ? [new(EfPropertyChain.NameOf(call) + " cannot be saved as " + ZeroOf(stored) + ", the database stores " + given + " instead", FixOf(given, offers))]
            : [];
    }

    private static bool IsKeptPlain(InvocationExpressionSyntax call, RuleContext context) =>
        EfPropertyChain.SymbolOf(call, context) is not { } property || TypeFacts.IsStored(property);

    private static bool LosesZero(ITypeSymbol stored, bool offers) => stored.SpecialType switch
    {
        SpecialType.System_Boolean => !offers,
        >= SpecialType.System_SByte and <= SpecialType.System_Double => true,
        _ => false,
    };

    private static bool ReplacesZero(ExpressionSyntax given, RuleContext context) =>
        context.ConstantOf(given) is { HasValue: true, Value: { } value } && !Zeroes.Contains(value);

    private static bool Offers(ITypeSymbol? builder) =>
        builder is not null && (!builder.GetMembers(Sentinel).IsEmpty || Offers(builder.BaseType));

    private static string ZeroOf(ITypeSymbol stored) => stored.SpecialType is SpecialType.System_Boolean ? "false" : "0";

    private static string FixOf(ArgumentSyntax given, bool offers) => offers
        ? "add .HasSentinel(" + given + ") and start the property at " + given
        : "make the property nullable, or start it at " + given + " and add .ValueGeneratedNever()";
}
