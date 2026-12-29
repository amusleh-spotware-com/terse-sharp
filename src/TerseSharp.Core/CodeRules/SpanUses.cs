using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SpanUses
{
    public static bool IsLookedAt(ExpressionSyntax text, RuleContext context) => text.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == text && access.Name.Identifier.ValueText is "Length" or "AsSpan",
        ElementAccessExpressionSyntax element => IsOneElement(element, text),
        ArgumentSyntax argument => HasSpanForm(argument, context),
        _ => false,
    };

    public static bool IsOneElement(ElementAccessExpressionSyntax element, ExpressionSyntax text) =>
        element.Expression == text && element.ArgumentList.Arguments is [{ Expression: not RangeExpressionSyntax }];

    public static bool IsCaptured(SyntaxNode use, SyntaxNode scope) => use.Ancestors()
        .TakeWhile(ancestor => ancestor != scope)
        .Any(static ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

    private static bool HasSpanForm(ArgumentSyntax argument, RuleContext context)
    {
        if (argument.Parent is not ArgumentListSyntax { Arguments: [var first, ..] arguments, Parent: InvocationExpressionSyntax call } || first != argument)
            return false;

        return context.SymbolOf(call) is IMethodSymbol { ReducedFrom: null } method
            && method.ContainingType.GetMembers(method.Name).Any(form => Mirrors(form, method, arguments.Count));
    }

    private static bool Mirrors(ISymbol form, IMethodSymbol method, int given) =>
        form is IMethodSymbol { Parameters: [{ Type: INamedTypeSymbol { Name: "ReadOnlySpan", TypeArguments: [{ SpecialType: SpecialType.System_Char }] } }, ..] parameters }
        && parameters.Take(given).Skip(1).Select(static parameter => parameter.Type).SequenceEqual(method.Parameters.Take(given).Skip(1).Select(static parameter => parameter.Type), SymbolEqualityComparer.Default)
        && parameters.Skip(given).All(static parameter => parameter.IsOptional);
}
