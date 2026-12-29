using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace TerseSharp.Core.CodeRules;

internal static class TokenSlot
{
    public static IParameterSymbol? Open(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.Model?.GetOperation(call, context.Token) is not IInvocationOperation operation)
            return null;

        var method = operation.TargetMethod.ReducedFrom ?? operation.TargetMethod;

        if (!IsCancellable(method))
            return null;

        var slot = method.Parameters.Any(TakesToken) ? LeftOut(operation) : Twin(method, call, context);

        return slot is { ContainingSymbol: IMethodSymbol owner } && IsEverywhere(owner, context) ? slot : null;
    }

    public static bool TakesToken(IParameterSymbol parameter) => TaskTypes.IsToken(parameter.Type);

    public static bool GathersValues(InvocationExpressionSyntax call, RuleContext context) =>
        context.Model?.GetOperation(call, context.Token) is IInvocationOperation operation
        && operation.Arguments.Any(static argument => argument.ArgumentKind is ArgumentKind.ParamArray or ArgumentKind.ParamCollection);

    public static bool StartsWork(IMethodSymbol method) =>
        TaskTypes.IsInTasks(method.ContainingType) && method.Name is "Run" or "StartNew" or "ContinueWith";

    public static bool IsCancellable(IMethodSymbol method) =>
        (TaskTypes.IsWork(method.ReturnType) || TaskTypes.IsStream(method.ReturnType)) && !StartsWork(method);

    private static IParameterSymbol? LeftOut(IInvocationOperation operation) => operation.Arguments
        .FirstOrDefault(static argument => argument.ArgumentKind is ArgumentKind.DefaultValue && TaskTypes.IsToken(argument.Parameter?.Type))?.Parameter;

    private static IParameterSymbol? Twin(IMethodSymbol method, InvocationExpressionSyntax call, RuleContext context) => method.ContainingType
        .GetMembers(method.Name)
        .OfType<IMethodSymbol>()
        .Where(other => IsTwin(other, method) && context.Model?.IsAccessible(call.SpanStart, other) is true)
        .Where(other => !MethodTwins.IsEnclosing(other, call, context))
        .Select(static other => other.Parameters.First(TakesToken))
        .FirstOrDefault();

    private static bool IsTwin(IMethodSymbol other, IMethodSymbol method)
    {
        if (other.IsStatic != method.IsStatic || other.Arity != method.Arity)
            return false;

        var built = method.Arity is 0 ? other : other.Construct([.. method.TypeArguments]);
        var rest = built.Parameters.RemoveAll(TakesToken);

        return rest.Length == built.Parameters.Length - 1 && rest.Length == method.Parameters.Length && MethodTwins.StartsLike(rest, method.Parameters);
    }

    private static bool IsEverywhere(IMethodSymbol owner, RuleContext context) =>
        context.Compilations.All(compilation => compilation.GetTypesByMetadataName(RuleGuards.FullName(owner.ContainingType)).Any(type => Declares(type, owner)));

    private static bool Declares(INamedTypeSymbol type, IMethodSymbol owner) => type.GetMembers(owner.Name)
        .OfType<IMethodSymbol>()
        .Any(member => member.Parameters.Length == owner.Parameters.Length && member.Parameters.Any(TakesToken));
}
