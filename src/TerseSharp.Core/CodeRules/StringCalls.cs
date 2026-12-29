using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StringCalls
{
    private const int LongestCallee = 80;

    public static string NameOf(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => "",
    };

    public static ImmutableArray<ExpressionSyntax> Operands(InvocationExpressionSyntax call) => (call.ArgumentList.Arguments, Receiver(call)) switch
    {
        ([var left, var right], _) => [left.Expression, right.Expression],
        ([var only], { } receiver) => [receiver, only.Expression],
        _ => [],
    };

    public static bool TakesOnlyText(InvocationExpressionSyntax call, RuleContext context) =>
        context.Model is null
        || context.SymbolOf(call) is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String, Parameters: [.., { Type.SpecialType: SpecialType.System_String }] };

    public static bool HasComparison(RuleContext context, SpecialType type, string member) =>
        !context.Compilations.IsDefaultOrEmpty
        && context.Compilations.All(compilation => compilation.GetSpecialType(type).GetMembers(member).Any(TakesComparison));

    public static string With(InvocationExpressionSyntax call, string added) => Rendered(Callee(call), call.ArgumentList.Arguments, added);

    public static string Rendered(string callee, IEnumerable<ArgumentSyntax> arguments, string added) =>
        callee + "(" + string.Join(", ", arguments.Select(RuleGuards.Shown).Append(added)) + ")";

    private static string Callee(InvocationExpressionSyntax call)
    {
        var text = call.Expression.ToString();

        return text.Length > LongestCallee || text.AsSpan().ContainsAny('\r', '\n') ? NameOf(call) : text;
    }

    private static ExpressionSyntax? Receiver(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax access => access.Expression,
        MemberBindingExpressionSyntax => call.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
        _ => null,
    };

    private static bool TakesComparison(ISymbol member) => member is IMethodSymbol { Parameters: [_, { Type.Name: nameof(StringComparison) }] };
}
