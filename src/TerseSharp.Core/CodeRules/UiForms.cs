using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiForms
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.UiCode, [SyntaxKind.InvocationExpression], TooEarly),
        new(PolicyRule.UiCode, [SyntaxKind.UsingStatement, SyntaxKind.LocalDeclarationStatement], Borrowed),
    ];

    private static ImmutableArray<RuleHit> TooEarly(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !IsOwnInvoke(call.Expression) || AsyncScope.FunctionOf(call) is not ConstructorDeclarationSyntax constructor)
            return [];

        if (UiSyntax.Names(constructor, MakesHandle) || (context.Model is not null && !IsControl(context.SymbolOf(call))))
            return [];

        return [new("calls " + CallSyntax.NameOf(call.Expression) + " in the constructor of " + constructor.Identifier.ValueText + ", before the window handle exists", "run the code directly, the constructor is on the UI thread, or call it in OnHandleCreated")];
    }

    private static bool IsOwnInvoke(ExpressionSyntax callee) =>
        CallSyntax.NameOf(callee) is "Invoke" or "BeginInvoke" && CallSyntax.ReceiverOf(callee) is null or ThisExpressionSyntax;

    private static bool MakesHandle(string name) => name is "Handle" or "CreateHandle" or "CreateControl" or "IsHandleCreated" or "InvokeRequired" or "Show";

    private static bool IsControl(ISymbol? called) => RuleGuards.IsNamed(called?.ContainingType, UiTypes.FormsControl);

    private static ImmutableArray<RuleHit> Borrowed(SyntaxNode node, RuleContext context) =>
    [
        .. DisposedBy(node)
            .Where(value => IsSharedName(value) && (context.Model is null || IsShared(context.SymbolOf(value))))
            .Select(static value => new RuleHit("disposes " + RuleGuards.Shown(value) + ", which the framework still uses", "use " + RuleGuards.Shown(value) + " without using") { At = value }),
    ];

    private static IEnumerable<ExpressionSyntax> DisposedBy(SyntaxNode node) => node switch
    {
        UsingStatementSyntax { Expression: { } value } => [value],
        UsingStatementSyntax { Declaration: { } declared } => ValuesOf(declared),
        LocalDeclarationStatementSyntax { UsingKeyword.RawKind: (int)SyntaxKind.UsingKeyword } local => ValuesOf(local.Declaration),
        _ => [],
    };

    private static IEnumerable<ExpressionSyntax> ValuesOf(VariableDeclarationSyntax declared) =>
        declared.Variables.Select(static variable => variable.Initializer?.Value).OfType<ExpressionSyntax>();

    private static bool IsSharedName(ExpressionSyntax value) => value is MemberAccessExpressionSyntax access
        && (access.Name.Identifier.ValueText is "Graphics" || CallSyntax.NameOf(access.Expression) is "Brushes" or "Pens" or "SystemBrushes" or "SystemPens");

    private static bool IsShared(ISymbol? value) => value is IPropertySymbol { ContainingType: var owner }
        && (RuleGuards.IsOrDerivesFrom(owner, "System.EventArgs")
            || RuleGuards.FullName(owner) is "System.Drawing.Brushes" or "System.Drawing.Pens" or "System.Drawing.SystemBrushes" or "System.Drawing.SystemPens");
}
