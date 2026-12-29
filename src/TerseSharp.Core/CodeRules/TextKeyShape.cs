using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextKeyShape
{
    private const string Lookup = "GetAlternateLookup";

    public static CodeRule Rule { get; } = new(PolicyRule.CopyToLook, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(ToString) } copied, ArgumentList.Arguments: [], Parent: ArgumentSyntax argument } text || OwnerOf(argument) is not { } owner)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (!IsCharacters(context.TypeOf(copied.Expression)) || !TakesSpans(owner, context) || RuleGuards.IsInQuery(text, context))
            return [];

        return [new(
            "builds the string " + RuleGuards.Shown(text) + " only to look it up in " + RuleGuards.Shown(owner),
            RuleGuards.Shown(owner) + "." + Lookup + "<ReadOnlySpan<char>>()" + Rest(argument, RuleGuards.Shown(copied.Expression)))];
    }

    private static ExpressionSyntax? OwnerOf(ArgumentSyntax argument) => argument.Parent?.Parent switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TryGetValue" or "ContainsKey" or "Contains" } access } call when call.ArgumentList.Arguments[0] == argument => access.Expression,
        ElementAccessExpressionSyntax { ArgumentList.Arguments.Count: 1 } access when !IsWritten(access) => access.Expression,
        _ => null,
    };

    private static bool IsWritten(ElementAccessExpressionSyntax access) => access.Parent is AssignmentExpressionSyntax assignment && assignment.Left == access;

    private static bool IsCharacters(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "ReadOnlySpan" or "Span", TypeArguments: [{ SpecialType: SpecialType.System_Char }] };

    private static bool TakesSpans(ExpressionSyntax owner, RuleContext context) =>
        context.TypeOf(owner) is INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_String }, ..] } type
        && context.Resolves(RuleGuards.FullName(type), Lookup)
        && context.Compiles(LanguageFeature.ParamsSpan);

    private static string Rest(ArgumentSyntax argument, string span) => argument.Parent?.Parent is InvocationExpressionSyntax call
        ? "." + CallSyntax.NameOf(call.Expression) + "(" + string.Join(", ", call.ArgumentList.Arguments.Skip(1).Select(RuleGuards.Shown).Prepend(span)) + ")"
        : "[" + span + "]";
}
