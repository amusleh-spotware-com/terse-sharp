using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ValuelessMethods
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.MethodDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax method || !IsValueless(method) || IsExpected(method))
            return [];

        if (context.Model is not null && !IsOwnEffect(method, context))
            return [];

        return [new(method.Identifier.ValueText + " returns no value, so it can only work by side effect", "return the new value and let the caller store it")];
    }

    private static bool IsValueless(MethodDeclarationSyntax method) =>
        (method.Body ?? (SyntaxNode?)method.ExpressionBody) is not null
        && (method.ReturnType is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword } || LifetimeScope.TypeName(method.ReturnType) is "Task" or "ValueTask");

    private static bool IsExpected(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText is "Main" or "Dispose" or "DisposeAsync"
        || method.Identifier.ValueText.StartsWith("Throw", StringComparison.Ordinal)
        || method.ParameterList.Parameters.Any(ParameterScope.IsHandedBack);

    private static bool IsOwnEffect(MethodDeclarationSyntax method, RuleContext context) =>
        context.DeclaredBy(method) is IMethodSymbol declared && GivesNothing(declared.ReturnType) && !IsCalledFromOutside(declared);

    private static bool GivesNothing(ITypeSymbol returned) =>
        returned.SpecialType is SpecialType.System_Void || RuleGuards.IsNamed(returned, "System.Threading.Tasks.Task") || RuleGuards.IsNamed(returned, "System.Threading.Tasks.ValueTask");

    private static bool IsCalledFromOutside(IMethodSymbol declared) => MemberContracts.IsFixed(declared) || MutableByDesign.IsMarked(declared);
}
