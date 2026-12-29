using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopChanges
{
    private const string Add = "Add";

    private static readonly FrozenSet<string> ListChanges = FrozenSet.Create(StringComparer.Ordinal, Add, "Insert", "Remove", "RemoveAt", "Clear");

    private static readonly FrozenSet<string> OnlyAdding = FrozenSet.Create(StringComparer.Ordinal, Add);

    private static readonly FrozenDictionary<string, FrozenSet<string>> Breaking = new Dictionary<string, FrozenSet<string>>(StringComparer.Ordinal)
    {
        ["System.Collections.Generic.List`1"] = ListChanges,
        ["System.Collections.ObjectModel.ObservableCollection`1"] = ListChanges,
        ["System.Collections.Generic.SortedSet`1"] = ListChanges,
        ["System.Collections.Generic.SortedDictionary`2"] = ListChanges,
        ["System.Collections.Generic.Dictionary`2"] = OnlyAdding,
        ["System.Collections.Generic.HashSet`1"] = OnlyAdding,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.InvocationExpression], Changed),
    ];

    private static ImmutableArray<RuleHit> Changed(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } || !ListChanges.Contains(ValueShapes.NameOf(access)))
            return [];

        if (LoopOver(access) is not { } loop || loop.Statement.DescendantNodes().Any(step => IsHarmless(step, loop, access)))
            return [];

        if (context.Model is not null && !Breaks(context.TypeOf(access.Expression), ValueShapes.NameOf(access)))
            return [];

        var collection = RuleGuards.Shown(access.Expression);

        return [new(RuleGuards.Shown(access) + " changes " + collection + " while the foreach reads it", "loop over " + collection + ".ToArray(), or collect the changes and apply them after the loop")];
    }

    private static CommonForEachStatementSyntax? LoopOver(MemberAccessExpressionSyntax access) => access
        .Ancestors()
        .TakeWhile(static ancestor => ancestor is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax))
        .OfType<CommonForEachStatementSyntax>()
        .FirstOrDefault(loop => loop.Statement.Span.Contains(access.Span) && ValueShapes.Same(ValueShapes.Bare(loop.Expression), access.Expression));

    private static bool IsHarmless(SyntaxNode step, CommonForEachStatementSyntax loop, MemberAccessExpressionSyntax access) =>
        step is AssignmentExpressionSyntax write
            ? ValueShapes.Same(write.Left, access.Expression)
            : step.Span.End > access.SpanStart && Leaves(step, loop);

    private static bool Leaves(SyntaxNode step, CommonForEachStatementSyntax loop) => step switch
    {
        ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax or GotoStatementSyntax => true,
        YieldStatementSyntax leave => leave.IsKind(SyntaxKind.YieldBreakStatement),
        BreakStatementSyntax => step.Ancestors().First(IsBreakable) == loop,
        _ => false,
    };

    private static bool IsBreakable(SyntaxNode node) => node
        is CommonForEachStatementSyntax
        or ForStatementSyntax
        or WhileStatementSyntax
        or DoStatementSyntax
        or SwitchStatementSyntax;

    private static bool Breaks(ITypeSymbol? type, string change) =>
        type is INamedTypeSymbol named && Breaking.TryGetValue(RuleGuards.FullName(named), out var changes) && changes.Contains(change);
}
