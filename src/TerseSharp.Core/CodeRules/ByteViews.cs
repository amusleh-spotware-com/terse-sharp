using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ByteViews
{
    public static bool IsSpan(ITypeSymbol? type) => type is INamedTypeSymbol { Name: "ReadOnlySpan" or "Span", TypeArguments: [{ SpecialType: SpecialType.System_Byte }] };

    public static bool IsMemory(ITypeSymbol? type) => type is INamedTypeSymbol { Name: "ReadOnlyMemory" or "Memory", TypeArguments: [{ SpecialType: SpecialType.System_Byte }] };

    public static bool TakesSpan(ExpressionSyntax bytes, RuleContext context) =>
        IsReadOnlySpan(context.ConvertedTypeOf(bytes)) || bytes.Parent is ArgumentSyntax { NameColon: null } argument && HasSpanTwin(argument, context);

    private static bool IsReadOnlySpan(ITypeSymbol? type) => type is { Name: "ReadOnlySpan" } && IsSpan(type);

    private static bool HasSpanTwin(ArgumentSyntax argument, RuleContext context) =>
        argument.Parent is ArgumentListSyntax { Parent: { } call } list
        && context.SymbolOf(call) is IMethodSymbol method
        && method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>().Any(other => IsTwin(other, method, list.Arguments.IndexOf(argument)));

    private static bool IsTwin(IMethodSymbol other, IMethodSymbol method, int position) =>
        other.Parameters.Length == method.Parameters.Length && IsSpanAt(other, position) && TakesTheRest(other, method);

    private static bool IsSpanAt(IMethodSymbol method, int position) => position < method.Parameters.Length && IsReadOnlySpan(method.Parameters[position].Type);

    private static bool TakesTheRest(IMethodSymbol other, IMethodSymbol method) =>
        other.IsStatic == method.IsStatic
        && IsSame(other.ReturnType, method.ReturnType)
        && other.Parameters.Zip(method.Parameters).All(static pair => Accepts(pair.First.Type, pair.Second.Type));

    private static bool Accepts(ITypeSymbol offered, ITypeSymbol written) => IsReadOnlySpan(offered) || IsSame(offered, written);

    private static bool IsSame(ITypeSymbol first, ITypeSymbol second) => SymbolEqualityComparer.Default.Equals(first, second);
}
