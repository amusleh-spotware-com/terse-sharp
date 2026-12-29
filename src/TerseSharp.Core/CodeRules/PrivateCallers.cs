using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PrivateCallers
{
    private const int MostHops = 3;

    public static bool HandOutsideText(IParameterSymbol parameter, RuleContext context, int hops)
    {
        if (parameter.ContainingSymbol is not IMethodSymbol method || IsOpen(method))
            return true;

        return hops < MostHops && CallsOf(method, context).Any(call => HandsOutside(call, parameter, context, hops + 1));
    }

    private static bool IsOpen(IMethodSymbol method) =>
        method is not ({ MethodKind: MethodKind.LocalFunction } or { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Private, Name: not "Main" });

    private static IEnumerable<InvocationExpressionSyntax> CallsOf(IMethodSymbol method, RuleContext context) => context.Model is { } model
        ? model.SyntaxTree.GetRoot(context.Token).DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => Calls(call, method, context))
        : [];

    private static bool Calls(InvocationExpressionSyntax call, IMethodSymbol method, RuleContext context) =>
        CallSyntax.NameOf(call.Expression).Equals(method.Name, StringComparison.Ordinal)
        && SymbolEqualityComparer.Default.Equals(context.SymbolOf(call)?.OriginalDefinition, method.OriginalDefinition);

    private static bool HandsOutside(InvocationExpressionSyntax call, IParameterSymbol parameter, RuleContext context, int hops) =>
        context.SymbolOf(call) is IMethodSymbol target
        && CallArguments.Find(call, target, parameter.Name) is { } given
        && BuiltText.Parts(given, context).Any(part => IsOutside(part.Value, context, hops));

    private static bool IsOutside(ExpressionSyntax? value, RuleContext context, int hops) =>
        value is not null && TextOrigins.IsOutside(value, context, hops);
}
