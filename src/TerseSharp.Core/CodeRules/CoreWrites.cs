using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CoreWrites
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.MethodDeclaration, SyntaxKind.GetAccessorDeclaration, SyntaxKind.SetAccessorDeclaration], Own),
        new(PolicyRule.FunctionalCore, [SyntaxKind.Parameter], Argument),
    ];

    private static ImmutableArray<RuleHit> Own(SyntaxNode node, RuleContext context)
    {
        var targets = node.DescendantNodes().Select(NameWrites.TargetOf).OfType<ExpressionSyntax>().Where(static target => NameWrites.OwnMember(target) is not null).ToArray();

        if (targets is [] || context.Model is null)
            return targets is [] ? [] : LifetimeScope.Candidate;

        var changed = targets.Select(context.SymbolOf).Where(static symbol => symbol is IFieldSymbol { IsStatic: false } or IPropertySymbol { IsStatic: false }).OfType<ISymbol>().ToArray();

        return changed is [var first, ..]
            ? [new("changes " + string.Join(", ", changed.Select(static symbol => symbol.Name).Distinct(StringComparer.Ordinal)) + " outside a constructor", Copy(first.ContainingType))]
            : [];
    }

    private static string Copy(INamedTypeSymbol type) =>
        type.IsRecord ? "return a changed copy using with" : "return a new " + type.Name + " that holds the changed values";

    private static ImmutableArray<RuleHit> Argument(SyntaxNode node, RuleContext context)
    {
        if (node is not ParameterSyntax parameter || ParameterScope.MethodBody(parameter) is not { } scope)
            return [];

        if (scope.DescendantNodes().FirstOrDefault(write => IsInside(write, parameter, context)) is { } first)
            return [new("changes the argument " + parameter.Identifier.ValueText, "return a changed copy of " + parameter.Identifier.ValueText) { At = first }];

        return context.Options.Enforces(PolicyRule.ImmutableData) ? [] : ChangedArguments.Judge(parameter, context);
    }

    private static bool IsInside(SyntaxNode write, ParameterSyntax parameter, RuleContext context) =>
        RootOf(NameWrites.TargetOf(write)) is { } root && ParameterScope.Names(root, parameter, context) && IsShared(root, context);

    private static bool IsShared(ExpressionSyntax root, RuleContext context) => context.Model is null || context.TypeOf(root)?.IsReferenceType is true;

    private static ExpressionSyntax? RootOf(ExpressionSyntax? target) => target is null ? null : OwnerOf(target) switch
    {
        null => null,
        IdentifierNameSyntax root => root,
        var owner => RootOf(owner),
    };

    private static ExpressionSyntax? OwnerOf(ExpressionSyntax target) =>
        target is ElementAccessExpressionSyntax element ? element.Expression : CallSyntax.ReceiverOf(target);
}
