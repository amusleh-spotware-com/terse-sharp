using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum LifetimeUse
{
    Look,
    Release,
    Escape,
}

internal static class LifetimeUses
{
    private static readonly FrozenSet<string> Releases = FrozenSet.Create(
        StringComparer.Ordinal,
        "Dispose",
        "DisposeAsync",
        "Close",
        "CloseAsync",
        "Stop",
        "StopAsync",
        "Shutdown");

    public static LifetimeUse Classify(IdentifierNameSyntax reference)
    {
        var whole = LifetimeScope.Whole(reference);

        return Member(whole) is { } member ? Called(member) : Plain(whole.Parent);
    }

    public static LifetimeUse Called(SimpleNameSyntax member) =>
        Releases.Contains(member.Identifier.ValueText) ? LifetimeUse.Release : LifetimeUse.Look;

    public static SimpleNameSyntax? Member(ExpressionSyntax whole) => whole.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == whole => access.Name,
        ConditionalAccessExpressionSyntax access when access.Expression == whole => access.WhenNotNull
            .DescendantNodesAndSelf()
            .OfType<MemberBindingExpressionSyntax>()
            .FirstOrDefault()?.Name,
        _ => null,
    };

    public static bool IsMemberName(IdentifierNameSyntax reference) => reference.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == reference => access.Expression is not ThisExpressionSyntax,
        MemberBindingExpressionSyntax or NameColonSyntax => true,
        _ => false,
    };

    private static LifetimeUse Plain(SyntaxNode? parent) => parent switch
    {
        UsingStatementSyntax => LifetimeUse.Release,
        IsPatternExpressionSyntax check when !check.DescendantNodes().OfType<SingleVariableDesignationSyntax>().Any() => LifetimeUse.Look,
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } => LifetimeUse.Look,
        _ => LifetimeUse.Escape,
    };
}
