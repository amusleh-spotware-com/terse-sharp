using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityMessages
{
    private static readonly FrozenSet<string> Lifecycle = FrozenSet.Create(StringComparer.Ordinal, "Awake", "OnEnable", "Start", "OnDisable", "OnDestroy");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.MethodDeclaration], Hiding),
    ];

    private static ImmutableArray<RuleHit> Hiding(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { ParameterList.Parameters.Count: 0 } method || !Lifecycle.Contains(method.Identifier.ValueText) || ReachesBase(method))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return context.DeclaredBy(method) is IMethodSymbol hiding && UnityTypes.IsBehaviour(hiding.ContainingType) && HiddenBy(hiding) is { } hidden
            ? [new(Named(hiding) + " hides " + Named(hidden) + ", which Unity then never calls", FixFor(hidden))]
            : [];
    }

    private static bool ReachesBase(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(static word => word.Kind() is SyntaxKind.OverrideKeyword or SyntaxKind.StaticKeyword)
        || method.DescendantNodes().Any(node => node is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } access && access.Name.Identifier.ValueText == method.Identifier.ValueText);

    private static IMethodSymbol? HiddenBy(IMethodSymbol hiding)
    {
        for (var parent = hiding.ContainingType.BaseType; parent is not null; parent = parent.BaseType)
        {
            if (parent.GetMembers(hiding.Name).OfType<IMethodSymbol>().FirstOrDefault(static method => method is { IsStatic: false, Parameters.IsEmpty: true }) is { } hidden)
                return IsEmpty(hidden) ? null : hidden;
        }

        return null;
    }

    private static bool IsEmpty(IMethodSymbol method) =>
        method.DeclaringSyntaxReferences.Any(static declared => declared.GetSyntax() is MethodDeclarationSyntax { Body.Statements.Count: 0 });

    private static string Named(IMethodSymbol method) => method.ContainingType.Name + "." + method.Name;

    private static string FixFor(IMethodSymbol hidden) => hidden is { IsSealed: false } and ({ IsVirtual: true } or { IsOverride: true })
        ? "write " + Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetText(hidden.DeclaredAccessibility) + " override and call base." + hidden.Name + "() first"
        : "make " + Named(hidden) + " protected virtual, override it and call base." + hidden.Name + "()";
}
