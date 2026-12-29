using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EarlyScriptCalls
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || ScriptOf(call) is not { } script || EarlyMethod(call) is not { } method)
            return [];

        if (context.Model is not null && !(IsScript(context.TypeOf(script)) && IsPrerendered(call, context)))
            return [];

        return [new("calls JavaScript in " + method.Identifier.ValueText + ", which throws while the page is prerendered", "move it to OnAfterRenderAsync, under if (firstRender)") { Advisory = true }];
    }

    public static bool IsFirstRender(SyntaxNode? function) =>
        function is MethodDeclarationSyntax { Identifier.ValueText: "OnInitialized" or "OnInitializedAsync" or "OnParametersSet" or "OnParametersSetAsync" };

    private static ExpressionSyntax? ScriptOf(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "InvokeAsync" or "InvokeVoidAsync" ? CallSyntax.ReceiverOf(call.Expression) : null;

    private static MethodDeclarationSyntax? EarlyMethod(InvocationExpressionSyntax call) =>
        StraightPath.FunctionOf(call) is MethodDeclarationSyntax method && IsFirstRender(method) && IsCertain(call, method) ? method : null;

    private static bool IsCertain(InvocationExpressionSyntax call, MethodDeclarationSyntax method) =>
        StraightPath.Reaches(call, method) && !StraightPath.IsTried(call, method);

    private static bool IsScript(ITypeSymbol? type) =>
        RuleGuards.IsOrDerivesFrom(type, "Microsoft.JSInterop.IJSRuntime") && !RuleGuards.IsOrDerivesFrom(type, "Microsoft.JSInterop.IJSInProcessRuntime");

    private static bool IsPrerendered(InvocationExpressionSyntax call, RuleContext context) =>
        BlazorTypes.ComponentOf(call, context) is { } component && !BlazorTypes.RunsInBrowser(context) && !SkipsPrerender(component, context);

    private static bool SkipsPrerender(INamedTypeSymbol component, RuleContext context) => component.DeclaringSyntaxReferences
        .SelectMany(declared => declared.GetSyntax(context.Token).DescendantNodes())
        .OfType<ArgumentSyntax>()
        .Any(IsNoPrerender);

    private static bool IsNoPrerender(ArgumentSyntax argument) =>
        argument.Expression.IsKind(SyntaxKind.FalseLiteralExpression)
        && argument.Parent?.Parent is ObjectCreationExpressionSyntax created
        && created.Type.ToString().EndsWith("RenderMode", StringComparison.Ordinal);
}
