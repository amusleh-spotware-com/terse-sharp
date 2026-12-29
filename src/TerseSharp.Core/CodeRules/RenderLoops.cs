using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RenderLoops
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (RenderRequest.Named(node) is not { } request || StepOf(request) is not { } step || AfterRender(step) is not { } method)
            return [];

        if (IsPaced(method) || !RenderRequest.IsRenderer(request, context) || IsThrottled(node, context))
            return [];

        return [new("calls StateHasChanged after every render, so the component renders forever", "guard it: if (" + FirstOf(method) + ") StateHasChanged()")];
    }

    private static InvocationExpressionSyntax? StepOf(ExpressionSyntax request) => request.Parent switch
    {
        InvocationExpressionSyntax call => call,
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax posted } when CallSyntax.NameOf(posted.Expression) is "InvokeAsync" => posted,
        _ => null,
    };

    private static MethodDeclarationSyntax? AfterRender(InvocationExpressionSyntax step) =>
        StraightPath.FunctionOf(step) is MethodDeclarationSyntax { Identifier.ValueText: "OnAfterRender" or "OnAfterRenderAsync", ParameterList.Parameters.Count: 1 } method
        && StraightPath.Reaches(step, method)
            ? method
            : null;

    private static string FirstOf(MethodDeclarationSyntax method) => method.ParameterList.Parameters[0].Identifier.ValueText;

    private static bool IsPaced(MethodDeclarationSyntax method) => method
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => CallSyntax.NameOf(call.Expression) is "Delay" or "WaitForNextTickAsync");

    private static bool IsThrottled(SyntaxNode node, RuleContext context) =>
        BlazorTypes.ComponentOf(node, context) is { } component && BlazorTypes.Declares(component, "ShouldRender");
}
