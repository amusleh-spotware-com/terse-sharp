using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfUntranslated
{
    private const string CharacterFix = "test the character after the query, or store the answer in a column";

    private const string WhileFix = "state the condition with Where, or sort and use Take or Skip";

    private static readonly FrozenDictionary<string, string> Members = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ToString"] = "compare the value itself, for example with a range, and format it after the query",
        ["Format"] = "compare the columns themselves, and format the text after the query",
        ["Split"] = "store the parts as rows, or ask the whole text with Contains",
        ["IsDigit"] = CharacterFix,
        ["IsLetter"] = CharacterFix,
        ["IsLetterOrDigit"] = CharacterFix,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> Steps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DistinctBy"] = "group by the key and take one row: GroupBy(...).Select(group => group.First())",
        ["TakeWhile"] = WhileFix,
        ["SkipWhile"] = WhileFix,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Called),
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Chained),
    ];

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } call || !Members.TryGetValue(CallSyntax.NameOf(call.Expression), out var fix) || !EfRegions.MayHold(call))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return IsUnknown(context.SymbolOf(call) as IMethodSymbol) && EfRegions.Around(call, context) is { } region && EfRegions.ReadsRow(call, region, context)
            ? [Hit(RuleGuards.Shown(call), fix)]
            : [];
    }

    private static ImmutableArray<RuleHit> Chained(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call || !Steps.TryGetValue(access.Name.Identifier.ValueText, out var fix))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfOperators.RunsInDatabase(call, context) && EfChains.RootOf(access.Expression, context) is not null
            ? [Hit(access.Name.Identifier.ValueText, fix)]
            : [];
    }

    private static RuleHit Hit(string shown, string fix) => new(shown + " has no SQL translation, so the query throws when it runs", fix);

    private static bool IsUnknown(IMethodSymbol? method) => method switch
    {
        { Name: nameof(ToString) } => method.Parameters is [{ Type.SpecialType: SpecialType.System_String }, ..],
        { ContainingType.SpecialType: SpecialType.System_String or SpecialType.System_Char } => true,
        _ => false,
    };
}
