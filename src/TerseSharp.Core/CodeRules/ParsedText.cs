using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ParsedText
{
    public static bool IsParsed(ExpressionSyntax text, RuleContext context) =>
        ParserOf(text) is { } call
        && context.SymbolOf(call) is IMethodSymbol { IsStatic: true, Name: nameof(int.Parse) or nameof(int.TryParse) } method
        && method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>().Any(other => Covers(other.Parameters, method.Parameters));

    private static InvocationExpressionSyntax? ParserOf(ExpressionSyntax text) =>
        text.Parent is ArgumentSyntax { NameColon: null, Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } } argument && call.ArgumentList.Arguments[0] == argument
            ? call
            : null;

    private static bool Covers(ImmutableArray<IParameterSymbol> spanned, ImmutableArray<IParameterSymbol> written) =>
        spanned is [{ Type: INamedTypeSymbol { Name: "ReadOnlySpan", TypeArguments: [{ SpecialType: SpecialType.System_Char }] } }, ..]
        && spanned.Length >= written.Length
        && spanned.Index().Skip(1).All(entry => entry.Index < written.Length ? IsSameKind(entry.Item, written[entry.Index]) : entry.Item.IsOptional);

    private static bool IsSameKind(IParameterSymbol first, IParameterSymbol second) =>
        first.RefKind == second.RefKind && string.Equals(first.Type.Name, second.Type.Name, StringComparison.Ordinal);
}
