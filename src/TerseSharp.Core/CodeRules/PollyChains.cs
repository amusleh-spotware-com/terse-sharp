using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PollyChains
{
    public static ExpressionSyntax Built(ExpressionSyntax step) =>
        NextOf(step) is { } next && !IsRun(next) ? Built(next) : step;

    public static InvocationExpressionSyntax? RunOf(ExpressionSyntax built) =>
        NextOf(built) is { } run && IsRun(run) ? run : null;

    public static bool CanOpenInOneRun(ExpressionSyntax built) => built
        .DescendantNodesAndSelf()
        .Any(static node => node is SimpleNameSyntax { Identifier.ValueText: "AddRetry" or "AddHedging" or "ManualControl" });

    private static InvocationExpressionSyntax? NextOf(ExpressionSyntax step) =>
        LibraryNames.IsReceiver(step) ? step.Parent?.Parent as InvocationExpressionSyntax : null;

    private static bool IsRun(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression).StartsWith("Execute", StringComparison.Ordinal);
}
