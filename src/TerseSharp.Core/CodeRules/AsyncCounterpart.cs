using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AsyncCounterpart
{
    private static readonly string[] InMemory = ["System.IO.MemoryStream", "System.IO.StringReader", "System.IO.StringWriter"];

    public static RuleHit? Judge(InvocationExpressionSyntax call, RuleContext context)
    {
        if (!AsyncScope.CanAwaitAt(call))
            return null;

        if (context.Model is null)
            return CallSyntax.Candidate;

        return CounterpartOf(call, context) is { } counterpart
            ? new(
                string.Create(CultureInfo.InvariantCulture, $"calls {CallSyntax.TextOf(call)} synchronously in an async method"),
                string.Create(CultureInfo.InvariantCulture, $"await {CallSyntax.TextOf(call.Expression)}Async{MethodTwins.ArgumentsFor(counterpart, call, context)}"))
            : null;
    }

    private static IMethodSymbol? CounterpartOf(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.SymbolOf(call) is not IMethodSymbol { Arity: 0 } called || IsExempt(called, call, context))
            return null;

        var method = called.ReducedFrom ?? called;
        var counterpart = MethodTwins.Hierarchy(method.ContainingType)
            .SelectMany(type => type.GetMembers(method.Name + "Async"))
            .OfType<IMethodSymbol>()
            .Where(candidate => IsCounterpart(candidate, method))
            .FirstOrDefault(candidate => MethodTwins.GathersLike(candidate, method));

        return counterpart is not null && IsUsable(counterpart, call, context) ? counterpart : null;
    }

    private static bool IsUsable(IMethodSymbol counterpart, InvocationExpressionSyntax call, RuleContext context) =>
        context.Model?.IsAccessible(call.SpanStart, counterpart) is true
            && context.Resolves(RuleGuards.FullName(counterpart.ContainingType), counterpart.Name)
            && !MethodTwins.IsEnclosing(counterpart, call, context);

    private static bool IsCounterpart(IMethodSymbol candidate, IMethodSymbol method) =>
        candidate.IsStatic == method.IsStatic && ReturnsSame(candidate, method) && TakesSame(candidate, method);

    private static bool ReturnsSame(IMethodSymbol candidate, IMethodSymbol method) => TaskTypes.ResultOf(candidate.ReturnType) is { } result
        ? MethodTwins.IsSame(result, method.ReturnType)
        : method.ReturnsVoid && TaskTypes.IsWork(candidate.ReturnType);

    private static bool TakesSame(IMethodSymbol candidate, IMethodSymbol method) =>
        MethodTwins.StartsLike(candidate.Parameters, method.Parameters)
            && candidate.Parameters.Skip(method.Parameters.Length).All(static extra => extra.IsOptional || TaskTypes.IsToken(extra.Type));

    private static bool IsExempt(IMethodSymbol method, InvocationExpressionSyntax call, RuleContext context) =>
        IsMeantToBeSynchronous(method) || IsInMemory(call, context) || IsTryAcquire(method, call, context);

    private static bool IsTryAcquire(IMethodSymbol method, InvocationExpressionSyntax call, RuleContext context) =>
        method.Name is "Wait" && BlockingCalls.IsPoll(call, context);

    private static bool IsMeantToBeSynchronous(IMethodSymbol method) => method.Name switch
    {
        "Dispose" or "IsDBNull" or "GetFieldValue" => true,
        "Add" or "AddRange" => method.ContainingNamespace.ToDisplayString().StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal),
        _ => method.ContainingNamespace is { Name: "Xml", ContainingNamespace.Name: "System" },
    };

    private static bool IsInMemory(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.ReceiverOf(call.Expression) is { } receiver
            && context.TypeOf(receiver) is { } type
            && InMemory.Any(name => RuleGuards.IsOrDerivesFrom(type, name));
}
