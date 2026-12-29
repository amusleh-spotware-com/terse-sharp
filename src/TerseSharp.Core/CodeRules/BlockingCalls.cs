using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BlockingCalls
{
    public static bool Blocks(ExpressionSyntax task, RuleContext context) =>
        TaskTypes.IsWork(context.TypeOf(task)) && !SettledTask.IsDone(task, context);

    public static RuleHit Hit(ExpressionSyntax blocking, ExpressionSyntax task) =>
        Blocked(blocking, AsyncScope.AwaitFix(blocking, RuleGuards.Shown(task)));

    public static RuleHit? Wait(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.Model is null)
            return CallSyntax.Candidate;

        if (CallSyntax.ReceiverOf(call.Expression) is not { } task || !TaskTypes.IsTask(context.TypeOf(task)))
            return AsyncCounterpart.Judge(call, context);

        if (SettledTask.IsDone(task, context))
            return null;

        return IsLimited(call, context)
            ? Blocked(call, AsyncScope.AwaitFix(call, RuleGuards.Shown(task) + ".WaitAsync with the same limit"))
            : Hit(call, task);
    }

    public static RuleHit? WaitMany(InvocationExpressionSyntax call, string awaitable, RuleContext context)
    {
        if (context.Model is null)
            return CallSyntax.Candidate;

        return context.SymbolOf(call) is IMethodSymbol { ContainingType: var owner } && TaskTypes.IsTask(owner)
            ? Blocked(call, AsyncScope.AwaitFix(call, "Task." + awaitable + " with the same tasks"))
            : null;
    }

    public static RuleHit? GetResult(InvocationExpressionSyntax call, RuleContext context)
    {
        if (CallSyntax.ReceiverOf(call.Expression) is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetAwaiter" } awaiter })
            return null;

        if (context.Model is null)
            return CallSyntax.Candidate;

        var task = CallSyntax.Unwrapped(awaiter.Expression);

        return AsyncScope.NameOf(AsyncScope.FunctionOf(call)) is not "GetResult" && Blocks(task, context) ? Hit(call, task) : null;
    }

    public static RuleHit? Sleep(InvocationExpressionSyntax call, RuleContext context)
    {
        if (!AsyncScope.CanAwaitAt(call))
            return null;

        if (context.Model is null)
            return CallSyntax.Candidate;

        if (context.SymbolOf(call) is not IMethodSymbol { ContainingType: var owner } || !RuleGuards.IsNamed(owner, "System.Threading.Thread"))
            return AsyncCounterpart.Judge(call, context);

        return IsPoll(call, context) ? null : Blocked(call, "await Task.Delay" + RuleGuards.Shown(call.ArgumentList));
    }

    public static bool IsPoll(InvocationExpressionSyntax call, RuleContext context) =>
        call.ArgumentList.Arguments is [{ Expression: var limit }, ..]
            && (context.ConstantOf(limit) is { HasValue: true, Value: 0 } || limit is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Zero" });

    private static RuleHit Blocked(ExpressionSyntax blocking, string fix) => new("blocks on " + CallSyntax.TextOf(blocking), fix);

    private static bool IsLimited(InvocationExpressionSyntax call, RuleContext context) =>
        call.ArgumentList.Arguments.Count > 0 && context.Resolves("System.Threading.Tasks.Task", "WaitAsync");
}
