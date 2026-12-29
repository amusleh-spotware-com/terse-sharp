using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedLocals
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [new(PolicyRule.Undisposed, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Created)];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionSyntax created || !UndisposedTypes.MayCreate(created) || LifetimeScope.Function(created) is null)
            return [];

        if (Problem(created, context) is not { } problem)
            return [];

        return context.Model is null || UndisposedTypes.Matters(created, context) ? [new(problem, Fix(created, context))] : [];
    }

    private static string? Problem(ExpressionSyntax created, RuleContext context) => LifetimeFates.FateOf(created) switch
    {
        CreatedFate.Step when LifetimeFates.IsAbandoned(created, context) || IsJsonStep(created, context) => "uses the " + context.TypeOf(created)?.Name + " for one step of a chain and never disposes it",
        CreatedFate.Local when LifetimeFates.IsAbandoned(created, context) => "never disposes " + NameOf(created),
        CreatedFate.Local when UndisposedExits.IsLate(created) => "can leave before " + NameOf(created) + " is disposed",
        _ => null,
    };

    private static string NameOf(ExpressionSyntax created) => LifetimeLocal.Holding(created)?.Name ?? "held";

    private static string Fix(ExpressionSyntax created, RuleContext context)
    {
        if (IsJsonStep(created, context) && created is InvocationExpressionSyntax parsed)
            return "JsonElement.Parse" + parsed.ArgumentList;

        var prefix = RuleGuards.IsOrDerivesFrom(context.TypeOf(created), "System.IDisposable") ? "" : "await ";
        var held = "var " + NameOf(created) + " = " + RuleGuards.Shown(created);

        return prefix + (context.Compiles(LanguageFeature.UsingDeclaration) ? "using " + held : "using (" + held + ") { ... }");
    }

    private static bool IsJsonStep(ExpressionSyntax created, RuleContext context) =>
        LifetimeUses.Member(created) is { Identifier.ValueText: "RootElement" }
        && ReadsText(created, context)
        && context.Resolves("System.Text.Json.JsonElement", "Parse");

    private static bool ReadsText(ExpressionSyntax created, RuleContext context) =>
        created is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var text }] }
        && context.TypeOf(text)?.SpecialType is SpecialType.System_String;
}
