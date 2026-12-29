using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorBodies
{
    private static readonly FrozenSet<string> Changing = FrozenSet.Create(StringComparer.Ordinal, "Now", "UtcNow", "Today", "NewGuid", "Shared");

    private static readonly FrozenSet<string> Clocks = FrozenSet.Create(StringComparer.Ordinal, "System.DateTime", "System.DateTimeOffset", "System.Guid", "System.Random");

    private static readonly FrozenSet<string> Mistakes = FrozenSet.Create(StringComparer.Ordinal, "System.Exception", "System.InvalidOperationException", "System.ArgumentException", "System.NotSupportedException");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SourceGenerator, [SyntaxKind.SimpleMemberAccessExpression], Read),
        new(PolicyRule.SourceGenerator, [SyntaxKind.ObjectCreationExpression], Created),
        new(PolicyRule.SourceGenerator, [SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression], Thrown),
    ];

    private static ImmutableArray<RuleHit> Read(SyntaxNode node, RuleContext context) => node switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "NormalizeWhitespace" } access when IsHere(access, context, IsRoslyn) =>
            [new("NormalizeWhitespace copies the whole generated tree on every run", "write the text with its indentation in a StringBuilder")],
        MemberAccessExpressionSyntax access when Changing.Contains(access.Name.Identifier.ValueText) && IsHere(access, context, IsClock) => [Unstable(access)],
        _ => [],
    };

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context) =>
        node is ObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: 0 } created && created.Type.GetLastToken().ValueText is "Random" && IsHere(created, context, IsClock)
            ? [Unstable(created)]
            : [];

    private static ImmutableArray<RuleHit> Thrown(SyntaxNode node, RuleContext context)
    {
        var thrown = (node as ThrowStatementSyntax)?.Expression ?? (node as ThrowExpressionSyntax)?.Expression;

        if (thrown is not ObjectCreationExpressionSyntax created || IsUnreachableOrCaught(node) || !IsHere(created, context, IsMistake))
            return [];

        return [new("throws " + created.Type + ", and the compiler then drops everything this generator makes", "report a diagnostic with ReportDiagnostic and return") { Advisory = true }];
    }

    private static RuleHit Unstable(ExpressionSyntax value) =>
        new(RuleGuards.Shown(value) + " gives the generated text a new value on every run", "leave it out: the same input must give the same text");

    private static bool IsHere(ExpressionSyntax value, RuleContext context, Func<INamedTypeSymbol, bool> isOwner) =>
        GeneratorApi.IsInside(value, context) && (context.Model is null || IsOwned(context.SymbolOf(value), isOwner));

    private static bool IsOwned(ISymbol? member, Func<INamedTypeSymbol, bool> isOwner) => member?.ContainingType is { } owner && isOwner(owner);

    private static bool IsRoslyn(INamedTypeSymbol owner) => owner.ContainingAssembly.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal);

    private static bool IsClock(INamedTypeSymbol owner) => Clocks.Contains(RuleGuards.FullName(owner));

    private static bool IsMistake(INamedTypeSymbol owner) => Mistakes.Contains(RuleGuards.FullName(owner));

    private static bool IsUnreachableOrCaught(SyntaxNode node) => node.Parent is SwitchExpressionArmSyntax || node.Ancestors().Any(static outer => outer switch
    {
        TryStatementSyntax { Catches.Count: > 0 } => true,
        SwitchSectionSyntax section => section.Labels.Any(SyntaxKind.DefaultSwitchLabel),
        _ => false,
    });
}
