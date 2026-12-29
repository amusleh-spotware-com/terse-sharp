using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiFormsControls
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.InvocationExpression], Cleared)];

    private static ImmutableArray<RuleHit> Cleared(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Clear", Expression: var owner } } || CallSyntax.NameOf(owner) is not "Controls" || !IsRefilled(owner))
            return [];

        if (context.Model is not null && !RuleGuards.IsOrDerivesFrom(context.TypeOf(owner), UiTypes.FormsControl + "+ControlCollection"))
            return [];

        var shown = RuleGuards.Shown(owner);

        return [new(shown + ".Clear() removes the old controls and does not dispose them", "dispose them instead: while (" + shown + ".Count > 0) " + shown + "[0].Dispose()") { Advisory = true }];
    }

    private static bool IsRefilled(ExpressionSyntax owner) =>
        owner.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method && !DisposesAny(method) && FillsAgain(method, owner);

    private static bool DisposesAny(MethodDeclarationSyntax method) =>
        UiSyntax.Names(method, static name => name.Contains("Dispose", StringComparison.Ordinal));

    private static bool FillsAgain(MethodDeclarationSyntax method, ExpressionSyntax owner) => method
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Where(call => call.SpanStart > owner.SpanStart)
        .Any(call => AddsNew(call, owner));

    private static bool AddsNew(InvocationExpressionSyntax call, ExpressionSyntax owner) =>
        call is { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" } access, ArgumentList.Arguments: [{ Expression: var added }] }
        && OperandSyntax.AreSame(access.Expression, owner)
        && IsNew(added);

    private static bool IsNew(ExpressionSyntax added) =>
        added is BaseObjectCreationExpressionSyntax || (added is IdentifierNameSyntax name && UiSyntax.CreatedLocal(name) is not null);
}
