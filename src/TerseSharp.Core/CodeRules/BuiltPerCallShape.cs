using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BuiltPerCallShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.PerCallFactory, [SyntaxKind.InvocationExpression, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionSyntax built || !IsCandidate(built))
            return [];

        if (context.Model is not { } model)
            return [CallSyntax.Candidate];

        if (!IsFactory(built, context) || !FixedInput.IsFixed(built, context) || !CallScope.RunsPerCall(built, context))
            return [];

        var type = context.TypeOf(built)?.ToMinimalDisplayString(model, built.SpanStart);

        return [new("builds the same " + type + " on every call", "private static readonly " + type + " Shared = " + RuleGuards.Shown(built))];
    }

    private static bool IsCandidate(ExpressionSyntax built) => built switch
    {
        InvocationExpressionSyntax call => CallSyntax.NameOf(call.Expression) is "Create" or "Parse" or "ToFrozenDictionary" or "ToFrozenSet",
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: > 1 } => true,
        _ => false,
    };

    private static bool IsFactory(ExpressionSyntax built, RuleContext context) =>
        context.SymbolOf(built) is IMethodSymbol method && RuleGuards.FullName(method.ContainingType) switch
        {
            "System.Buffers.SearchValues" => true,
            "System.Text.CompositeFormat" => true,
            "System.Collections.Frozen.FrozenDictionary" or "System.Collections.Frozen.FrozenSet" => method.Name is "ToFrozenDictionary" or "ToFrozenSet",
            "System.Text.RegularExpressions.Regex" => built is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [_, var options, ..] } && IsCompiled(options.Expression, context),
            _ => false,
        };

    private static bool IsCompiled(ExpressionSyntax options, RuleContext context) =>
        context.ConstantOf(options) is { HasValue: true, Value: int value } && ((RegexOptions)value).HasFlag(RegexOptions.Compiled);
}
