using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebOptionsShape
{
    private const string Options = "System.Text.Json.JsonSerializerOptions";

    public static CodeRule Rule { get; } = new(PolicyRule.PerCallFactory, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments: [{ Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Web" } }] } created)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsWeb(created, context) && IsOnlyPassedToJson(created, context)
            ? [new("builds options that the framework already keeps as JsonSerializerOptions.Web", "JsonSerializerOptions.Web")]
            : [];
    }

    private static bool IsWeb(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(created), Options) && context.Resolves(Options, "Web");

    private static bool IsOnlyPassedToJson(BaseObjectCreationExpressionSyntax created, RuleContext context) => LocalUses.VariableOf(created) is { } variable
        ? LocalUses.UsesOf(variable, context) is { Length: > 0 } uses && uses.All(use => IsPassedToJson(use, context))
        : IsPassedToJson(created, context);

    private static bool IsPassedToJson(ExpressionSyntax options, RuleContext context) =>
        options.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
        && context.SymbolOf(call) is IMethodSymbol method
        && method.ContainingNamespace.ToDisplayString() is "System.Text.Json" or "System.Net.Http.Json";
}
