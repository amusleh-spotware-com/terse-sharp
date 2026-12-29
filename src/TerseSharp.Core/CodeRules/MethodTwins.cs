using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MethodTwins
{
    public static bool IsSame(ISymbol? first, ISymbol? second) => SymbolEqualityComparer.Default.Equals(first, second);

    public static bool StartsLike(ImmutableArray<IParameterSymbol> longer, ImmutableArray<IParameterSymbol> shorter) =>
        shorter.Length <= longer.Length && shorter.Zip(longer).All(static pair => IsSameKind(pair.First, pair.Second));

    public static bool GathersLike(IMethodSymbol longer, IMethodSymbol shorter) =>
        shorter.Parameters is not [.., { IsParams: true } values] || longer.Parameters[values.Ordinal].IsParams;

    public static bool IsEnclosing(IMethodSymbol method, SyntaxNode node, RuleContext context) => node.Ancestors()
        .OfType<MethodDeclarationSyntax>()
        .Any(outer => context.DeclaredBy(outer) is IMethodSymbol declared && Declares(declared, method.OriginalDefinition));

    public static IEnumerable<ITypeSymbol> Hierarchy(ITypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            yield return current;
    }

    private static bool IsSameKind(IParameterSymbol first, IParameterSymbol second) =>
        first.RefKind == second.RefKind && IsSame(first.Type, second.Type);

    private static bool Declares(IMethodSymbol declared, IMethodSymbol method) =>
        IsSame(declared, method) || IsSame(declared.OverriddenMethod, method);

    public static string ArgumentsFor(IMethodSymbol counterpart, InvocationExpressionSyntax call, RuleContext context)
    {
        var given = RuleGuards.Shown(call.ArgumentList);
        var needsToken = counterpart.Parameters.Skip(call.ArgumentList.Arguments.Count).Any(static extra => !extra.IsOptional && TaskTypes.IsToken(extra.Type));

        if (!needsToken || !given.EndsWith(')'))
            return given;

        var token = TokenReach.From(call, context) ?? "CancellationToken.None";

        return string.Concat(given.AsSpan(0, given.Length - 1), call.ArgumentList.Arguments.Count is 0 ? "" : ", ", token, ")");
    }
}
