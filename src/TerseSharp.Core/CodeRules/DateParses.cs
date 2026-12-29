using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateParses
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call || !IsParse(access) || !NamesADate(access.Expression))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(call, context));
    }

    private static bool IsParse(MemberAccessExpressionSyntax access) =>
        access.Name.Identifier.ValueText is "Parse" or "TryParse" or "ParseExact" or "TryParseExact";

    private static bool NamesADate(ExpressionSyntax type) => type switch
    {
        MemberAccessExpressionSyntax qualified => NamesADate(qualified.Name),
        IdentifierNameSyntax name => name.Identifier.ValueText is nameof(DateTime) or nameof(DateTimeOffset) or nameof(DateOnly) or nameof(TimeOnly),
        _ => false,
    };

    private static RuleHit? Hit(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.SymbolOf(call)?.ContainingType is not { } owner || !DateFormatSites.IsDateOrTime(owner))
            return null;

        var arguments = DateParseArguments.Split(call, context);

        return arguments.NamesCulture
            ? DateParseStyles.Find(call, arguments.Style, context)
            : new($"{owner.Name}.{StringCalls.NameOf(call)} reads the text by the current culture", Explicit(call, arguments, owner));
    }

    private static string Explicit(InvocationExpressionSyntax call, DateParseArguments arguments, INamedTypeSymbol owner)
    {
        string?[] texts =
        [
            .. arguments.Texts.Select(RuleGuards.Shown),
            "CultureInfo.InvariantCulture",
            arguments.Style is null ? DefaultStyle(arguments, owner) : RuleGuards.Shown(arguments.Style),
            arguments.Output is null ? null : RuleGuards.Shown(arguments.Output),
        ];

        return $"{RuleGuards.Shown(call.Expression)}({string.Join(", ", texts.OfType<string>())}) - write CultureInfo.CurrentCulture for text a person types";
    }

    private static string? DefaultStyle(DateParseArguments arguments, INamedTypeSymbol owner) => (DateReads.IsDateTime(owner), arguments.Texts.Length, arguments.Output) switch
    {
        (true, 1, _) => "DateTimeStyles.RoundtripKind",
        (_, _, not null) => "DateTimeStyles.None",
        _ => null,
    };
}
