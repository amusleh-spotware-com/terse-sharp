using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedTeardown
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Undisposed, [SyntaxKind.MethodDeclaration], Overridden),
        new(PolicyRule.Undisposed, [SyntaxKind.MethodDeclaration], Different) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Overridden(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: "Dispose", ParameterList.Parameters: [{ Type: PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.BoolKeyword } } flag] } method || !IsSilentOverride(method))
            return [];

        if (context.Model is not null && !(context.DeclaredBy(method) is IMethodSymbol { OverriddenMethod: { } overridden } && DoesWork(overridden, context)))
            return [];

        return [new("the override of Dispose(bool) never calls its base", "end it with base.Dispose(" + flag.Identifier + ")")];
    }

    private static bool IsSilentOverride(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.OverrideKeyword) && !method.DescendantNodes().OfType<BaseExpressionSyntax>().Any();

    private static bool DoesWork(IMethodSymbol overridden, RuleContext context) =>
        !overridden.IsAbstract
        && RuleGuards.FullName(overridden.ContainingType) is not ("System.IO.Stream" or "System.IO.TextReader" or "System.IO.TextWriter" or "System.Net.Http.HttpMessageHandler")
        && !overridden.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(context.Token) is MethodDeclarationSyntax { Body.Statements.Count: 0 });

    private static ImmutableArray<RuleHit> Different(SyntaxNode node, RuleContext context) =>
        node is MethodDeclarationSyntax { Identifier.ValueText: "DisposeAsync", ParameterList.Parameters.Count: 0, Parent: TypeDeclarationSyntax owner } later && Sync(owner) is { } sync
            ? [.. Left(later, sync, owner), .. Left(sync, later, owner)]
            : [];

    private static MethodDeclarationSyntax? Sync(TypeDeclarationSyntax owner) => owner.Members
        .OfType<MethodDeclarationSyntax>()
        .FirstOrDefault(static method => method is { Identifier.ValueText: "Dispose", ParameterList.Parameters.Count: 0 });

    private static IEnumerable<RuleHit> Left(MethodDeclarationSyntax skips, MethodDeclarationSyntax releases, TypeDeclarationSyntax owner) => HandsOver(skips)
        ? []
        : Released(releases, owner)
            .Where(name => !LifetimeScope.Named([skips], name).Any())
            .Select(name => new RuleHit(skips.Identifier + " leaves " + name + " open, which " + releases.Identifier + " releases", "dispose " + name + " in " + skips.Identifier + " too") { At = skips });

    private static bool HandsOver(MethodDeclarationSyntax method) => method.DescendantNodes().Any(static node => node switch
    {
        InvocationExpressionSyntax { Expression: IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } } => true,
        CastExpressionSyntax { Expression: ThisExpressionSyntax } or ThrowStatementSyntax or ThrowExpressionSyntax => true,
        _ => false,
    });

    private static IEnumerable<string> Released(MethodDeclarationSyntax method, TypeDeclarationSyntax owner) => owner.Members
        .OfType<FieldDeclarationSyntax>()
        .SelectMany(static field => field.Declaration.Variables)
        .Select(static variable => variable.Identifier.ValueText)
        .Where(name => LifetimeScope.Named([method], name).Any(static use => !LifetimeUses.IsMemberName(use) && LifetimeUses.Classify(use) is LifetimeUse.Release));
}
