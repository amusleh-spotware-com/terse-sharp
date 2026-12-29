using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CultureTextCalls
{
    private const string Ordinal = "StringComparison.Ordinal";

    private const string IgnoreCase = "StringComparison.OrdinalIgnoreCase";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.CultureDefault, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || Replacement(call, context) is not { } fix)
            return [];

        if (!FollowsCulture(call, context) || RuleGuards.IsInQuery(call, context) || CaseFolds.InCall(call, context) is not null)
            return [];

        return [new(StringCalls.NameOf(call) + " takes its comparison from the current culture", fix)];
    }

    private static string? Replacement(InvocationExpressionSyntax call, RuleContext context) => StringCalls.NameOf(call) switch
    {
        nameof(string.StartsWith) or nameof(string.EndsWith) or nameof(string.IndexOf) or nameof(string.LastIndexOf) => Search(call, context),
        nameof(string.Compare) => Compare(call, context),
        nameof(string.CompareTo) => CompareTo(call),
        _ => null,
    };

    private static string? Search(InvocationExpressionSyntax call, RuleContext context) =>
        call.ArgumentList.Arguments is [var sought, ..] && !StringOperands.IsVacant(sought.Expression, context) ? StringCalls.With(call, Ordinal) : null;

    private static string Compare(InvocationExpressionSyntax call, RuleContext context)
    {
        var arguments = call.ArgumentList.Arguments;

        return FollowsCulture(call, context) && context.SymbolOf(call) is IMethodSymbol { Parameters: [.., { Type.SpecialType: SpecialType.System_Boolean }] }
            ? StringCalls.Rendered("string.Compare", arguments.Take(arguments.Count - 1), Casing(arguments[^1].Expression, context))
            : StringCalls.With(call, Ordinal);
    }

    private static string? CompareTo(InvocationExpressionSyntax call) =>
        call is { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [var other] } && !access.GetFirstToken().IsKind(SyntaxKind.DotToken)
            ? "string.Compare(" + RuleGuards.Shown(access.Expression) + ", " + RuleGuards.Shown(other) + ", " + Ordinal + ")"
            : null;

    private static string Casing(ExpressionSyntax loose, RuleContext context) => context.ConstantOf(loose).Value switch
    {
        true => IgnoreCase,
        false => Ordinal,
        _ => RuleGuards.Shown(loose) + " ? " + IgnoreCase + " : " + Ordinal,
    };

    private static bool FollowsCulture(InvocationExpressionSyntax call, RuleContext context) =>
        context.Model is null
        || (context.SymbolOf(call) is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String, Parameters: [{ Type.SpecialType: SpecialType.System_String }, ..] } method
            && !method.Parameters.Any(NamesItsRule));

    private static bool NamesItsRule(IParameterSymbol parameter) => parameter.Type.Name is nameof(StringComparison) or nameof(CultureInfo);
}
