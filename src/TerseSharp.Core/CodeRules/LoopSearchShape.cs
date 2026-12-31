using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopSearchShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.LinqWaste, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (LoopSearch.From(node) is not { } search)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return WalksItems(search.Access, context) && IsHeld(search.List, search.Loop, context) && HasKey(search, context)
            ? [new("searches " + RuleGuards.Shown(search.List) + " from its start on every round of the loop", search.Fix)]
            : [];
    }

    private static bool WalksItems(MemberAccessExpressionSyntax access, RuleContext context) =>
        IsSearch(context.SymbolOf(access)) && !RuleGuards.IsInQuery(access, context) && !SourceRoot.IsConcurrent(context.TypeOf(access.Expression));

    private static bool IsSearch(ISymbol? called) =>
        called is IMethodSymbol method && (LinqCalls.IsLinq(method) || RuleGuards.IsNamed(method.ContainingType, "System.Collections.Generic.List`1"));

    private static bool IsHeld(IdentifierNameSyntax list, SyntaxNode loop, RuleContext context) => context.SymbolOf(list) switch
    {
        ILocalSymbol or IParameterSymbol when context.SymbolOf(list) is { } held && IsSettled(held, loop, context) => EnclosingLoop.UsesOf(loop, held, context).All(use => OnlyReads(use, context)),
        _ => false,
    };

    private static bool IsSettled(ISymbol held, SyntaxNode loop, RuleContext context) => !EnclosingLoop.Declares(loop, held) && !IsWrittenOut(held, context);

    private static bool IsWrittenOut(ISymbol held, RuleContext context) =>
        held.DeclaringSyntaxReferences is [var declared]
        && declared.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: CollectionExpressionSyntax { Elements.Count: > 0 } or ArrayCreationExpressionSyntax { Initializer: not null } or ImplicitArrayCreationExpressionSyntax };

    private static bool OnlyReads(IdentifierNameSyntax use, RuleContext context) => use.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == use && (LoopSearch.OnlyPicks(access.Name) || !CollectionCalls.MayChange(access.Name, context)),
        ForEachStatementSyntax => true,
        ElementAccessExpressionSyntax { Parent: not AssignmentExpressionSyntax } => true,
        _ => false,
    };

    private static bool HasKey(LoopSearch search, RuleContext context) => IsHashed(context.TypeOf(search.Test.Key)) && IsAsked(search, context) && Varies(search.Test.Wanted, search.Loop, context);

    private static bool IsAsked(LoopSearch search, RuleContext context) =>
        SymbolEqualityComparer.Default.Equals(context.TypeOf(search.Test.Key), context.TypeOf(search.Test.Wanted))
        && !EnclosingLoop.Writes(search.Loop, search.Test.Key.Name.Identifier.ValueText);

    private static bool Varies(ExpressionSyntax wanted, SyntaxNode loop, RuleContext context) => wanted.DescendantNodesAndSelf()
        .OfType<IdentifierNameSyntax>()
        .Any(name => context.SymbolOf(name) is ILocalSymbol local && EnclosingLoop.Declares(loop, local));

    private static bool IsHashed(ITypeSymbol? key) => key switch
    {
        { SpecialType: SpecialType.System_Object or SpecialType.System_Single or SpecialType.System_Double } or null => false,
        { SpecialType: not SpecialType.None } or { TypeKind: TypeKind.Enum } or { IsRecord: true } => true,
        _ => RuleGuards.HasOwnEquality(key),
    };
}
