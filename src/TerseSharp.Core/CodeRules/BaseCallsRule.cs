using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BaseCallsRule
{
    public const string Methods = "methods";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.BaseCalls, [SyntaxKind.MethodDeclaration], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax method || !IsListed(method, context) || CallsBase(method))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.DeclaredBy(method) is IMethodSymbol { Name: var name, OverriddenMethod: { IsAbstract: false } replaced } && !IsEmpty(replaced, context)
            ? [new("overrides " + replaced.ContainingType.Name + "." + name + " and never calls it", "call base." + name + "(...) so the base class does its own part")]
            : [];
    }

    private static bool IsEmpty(IMethodSymbol replaced, RuleContext context) => replaced.OriginalDefinition.DeclaringSyntaxReferences
        .Any(part => part.GetSyntax(context.Token) is MethodDeclarationSyntax { Body.Statements.Count: 0 });

    private static bool IsListed(MethodDeclarationSyntax method, RuleContext context) =>
        method.Modifiers.Any(SyntaxKind.OverrideKeyword) && context.Settings(PolicyRule.BaseCalls, Methods).Contains(method.Identifier.ValueText);

    private static bool CallsBase(MethodDeclarationSyntax method) => method.DescendantNodes()
        .OfType<MemberAccessExpressionSyntax>()
        .Any(access => access.Expression is BaseExpressionSyntax && string.Equals(access.Name.Identifier.ValueText, method.Identifier.ValueText, StringComparison.Ordinal));
}
