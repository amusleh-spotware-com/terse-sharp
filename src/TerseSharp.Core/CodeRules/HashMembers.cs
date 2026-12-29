using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class HashMembers
{
    private const string EqualsName = nameof(Equals);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.MethodDeclaration], Uncompared),
    ];

    private static ImmutableArray<RuleHit> Uncompared(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: nameof(GetHashCode), ParameterList.Parameters.Count: 0 } hash || ComparisonsBeside(hash) is not [_, ..] comparisons)
            return [];

        if (context.Model is null)
            return [Hit("a member")];

        var compared = ReadBy(comparisons, context);

        if (comparisons.Any(PassesSelf) || !compared.All(IsState))
            return [];

        return [.. ReadBy([hash], context).Where(member => IsState(member) && !compared.Contains(member) && !IsCache(member, hash, context)).Select(static member => Hit(member.Name))];
    }

    private static MethodDeclarationSyntax[] ComparisonsBeside(MethodDeclarationSyntax hash) =>
        hash.Parent is TypeDeclarationSyntax owner && !owner.Modifiers.Any(SyntaxKind.PartialKeyword)
            ? [.. owner.Members.OfType<MethodDeclarationSyntax>().Where(static method => method.Identifier.ValueText is EqualsName)]
            : [];

    private static HashSet<ISymbol> ReadBy(MethodDeclarationSyntax[] methods, RuleContext context)
    {
        var owner = context.DeclaredBy(methods[0])?.ContainingType;

        return methods
            .SelectMany(static method => method.DescendantNodes().OfType<SimpleNameSyntax>())
            .Select(name => context.SymbolOf(name)?.OriginalDefinition)
            .OfType<ISymbol>()
            .Where(symbol => IsOwnMember(symbol, owner))
            .ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
    }

    private static bool IsOwnMember(ISymbol symbol, INamedTypeSymbol? owner) =>
        symbol is { Name: not EqualsName, Kind: SymbolKind.Field or SymbolKind.Property or SymbolKind.Method }
        && symbol is not IFieldSymbol { IsStatic: true }
        && SymbolEqualityComparer.Default.Equals(symbol.ContainingType, owner);

    private static bool IsState(ISymbol member) =>
        member is IFieldSymbol || member.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, member));

    private static bool PassesSelf(MethodDeclarationSyntax method) => method
        .DescendantNodes()
        .OfType<ThisExpressionSyntax>()
        .Any(static self => self.Parent is not MemberAccessExpressionSyntax
            && self.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: nameof(ReferenceEquals) } } });

    private static bool IsCache(ISymbol member, MethodDeclarationSyntax hash, RuleContext context) =>
        member.Name.Contains("hash", StringComparison.OrdinalIgnoreCase)
        || RuleGuards.IsOrDerivesFrom((member as IFieldSymbol)?.Type ?? (member as IPropertySymbol)?.Type, "System.Collections.Generic.IEqualityComparer`1")
        || hash.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(write => SymbolEqualityComparer.Default.Equals(context.SymbolOf(write.Left)?.OriginalDefinition, member));

    private static RuleHit Hit(string member) => new("GetHashCode reads " + member + ", which Equals ignores", "leave " + member + " out of GetHashCode, or compare it in Equals");
}
