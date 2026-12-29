using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiSharedDefaults
{
    private static readonly ImmutableArray<string> Mutable =
    [
        "System.Collections.Generic.List`1",
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.ObjectModel.ObservableCollection`1",
        "Avalonia.Collections.AvaloniaList`1",
    ];

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.InvocationExpression], Shared)];

    private static ImmutableArray<RuleHit> Shared(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !IsRegistration(CallSyntax.NameOf(call.Expression)) || !call.ArgumentList.Arguments.Any(static argument => argument.Expression is BaseObjectCreationExpressionSyntax))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return context.SymbolOf(call) is IMethodSymbol target && DefaultOf(call, target, context) is { } value && FixOf(target, value) is { } fix
            ? [new("all instances share the one " + context.TypeOf(value)?.Name + " given as the default value", fix) { At = value }]
            : [];
    }

    private static bool IsRegistration(string name) =>
        name is "Create" or "CreateAttached" or "CreateReadOnly" or "CreateAttachedReadOnly" or "Register" or "RegisterAttached";

    private static BaseObjectCreationExpressionSyntax? DefaultOf(InvocationExpressionSyntax call, IMethodSymbol target, RuleContext context) =>
        CallArguments.Find(call, target, "defaultValue") is BaseObjectCreationExpressionSyntax value && Mutable.Any(type => RuleGuards.IsOrDerivesFrom(context.TypeOf(value), type))
            ? value
            : null;

    private static string? FixOf(IMethodSymbol target, ExpressionSyntax value) => RuleGuards.FullName(target.ContainingType) switch
    {
        "Microsoft.Maui.Controls.BindableProperty" => "pass defaultValueCreator: static _ => " + RuleGuards.Shown(value) + " instead",
        "Avalonia.AvaloniaProperty" => "leave the default out and set " + RuleGuards.Shown(value) + " in the constructor",
        _ => null,
    };
}
