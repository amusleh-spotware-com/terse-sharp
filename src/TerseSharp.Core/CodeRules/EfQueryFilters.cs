using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfQueryFilters
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Frozen),
    ];

    private static ImmutableArray<RuleHit> Frozen(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [.., { Expression: LambdaExpressionSyntax filter }] } call || CallSyntax.NameOf(call.Expression) is not "HasQueryFilter")
            return [];

        if (context.Model is not { } model)
            return ExceptionSyntax.Candidate;

        if (!EfNames.IsEf(context.SymbolOf(call)) || HasOwnCacheKey(model.Compilation, context.Token))
            return [];

        return filter.Body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().FirstOrDefault(name => EfFrozenValues.IsFrozen(name, context)) is { } frozen
            ? [new("the query filter keeps the value " + frozen + " had when the model was first built, for every later context", Read(frozen, context)) { At = frozen }]
            : [];
    }

    private static bool HasOwnCacheKey(Compilation compilation, CancellationToken token) =>
        compilation.ContainsSymbolsWithName(static name => name.Contains("ModelCacheKey", StringComparison.Ordinal), SymbolFilter.Type, token);

    private static string Read(IdentifierNameSyntax frozen, RuleContext context) =>
        IsInContext(frozen, context) && EfChains.StartOf(context.SymbolOf(frozen) as ILocalSymbol, context) is { } start
            ? "read " + RuleGuards.Shown(start) + " inside the filter instead of " + frozen
            : "set the filter in OnModelCreating and read the value from a property of the DbContext, which EF Core evaluates per query";

    private static bool IsInContext(IdentifierNameSyntax frozen, RuleContext context) =>
        frozen.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } owner && EfNames.IsContext(context.DeclaredBy(owner) as ITypeSymbol);
}

internal static class EfFrozenValues
{
    public static bool IsFrozen(IdentifierNameSyntax name, RuleContext context) => context.SymbolOf(name) switch
    {
        ILocalSymbol { IsConst: false } local => IsPlain(local.Type) && EfChains.StartOf(local, context) is { } start && IsHandedIn(start, context),
        IParameterSymbol given => IsPlain(given.Type) && IsFromConstructor(given) && !EfNames.IsContext(given.ContainingType),
        IFieldSymbol field => IsPlain(field.Type) && IsKept(field, name, context),
        IPropertySymbol property => IsPlain(property.Type) && TypeFacts.IsStored(property) && IsKept(property, name, context),
        _ => false,
    };

    private static bool IsPlain(ITypeSymbol type) => type.IsValueType || type.SpecialType is SpecialType.System_String;

    private static bool IsFromConstructor(IParameterSymbol given) => given.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor };

    private static bool IsKept(ISymbol member, IdentifierNameSyntax name, RuleContext context) =>
        IsGiven(member, name, context) && !EfNames.IsContext(member.ContainingType);

    private static bool IsHandedIn(ExpressionSyntax start, RuleContext context) =>
        start.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => IsSource(name, context));

    private static bool IsSource(IdentifierNameSyntax name, RuleContext context) => context.SymbolOf(name) switch
    {
        IParameterSymbol given => IsFromConstructor(given),
        { Kind: SymbolKind.Field or SymbolKind.Property } member => IsGiven(member, name, context),
        _ => false,
    };

    private static bool IsGiven(ISymbol member, IdentifierNameSyntax name, RuleContext context) =>
        !member.IsStatic && IsOwn(name) && StartsEmpty(member, context.Token);

    private static bool IsOwn(IdentifierNameSyntax name) =>
        name.Parent is not MemberAccessExpressionSyntax access || access.Expression == name || access.Expression is ThisExpressionSyntax;

    private static bool StartsEmpty(ISymbol member, CancellationToken token) => member.DeclaringSyntaxReferences is [var declared]
        && declared.GetSyntax(token) is not (VariableDeclaratorSyntax { Initializer: not null } or PropertyDeclarationSyntax { Initializer: not null });
}
