using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorApi
{
    public static bool IsGenerator(TypeDeclarationSyntax type, RuleContext context) =>
        IsLikely(type) && (context.Model is null || IsImplemented(context.DeclaredBy(type) as ITypeSymbol));

    public static bool IsInside(SyntaxNode node, RuleContext context) =>
        node.Ancestors().OfType<TypeDeclarationSyntax>().Any(type => IsGenerator(type, context));

    public static bool IsOutput(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "RegisterSourceOutput" or "RegisterImplementationSourceOutput";

    public static bool RunsPerItem(ITypeSymbol? provider) =>
        RuleGuards.IsNamed(provider, "Microsoft.CodeAnalysis.IncrementalValuesProvider`1");

    public static ITypeSymbol? ValueOf(ITypeSymbol? provider) =>
        provider is INamedTypeSymbol { TypeArguments: [var value] } && (RunsPerItem(provider) || RuleGuards.IsNamed(provider, "Microsoft.CodeAnalysis.IncrementalValueProvider`1"))
            ? value
            : null;

    public static bool HoldsCompilation(ITypeSymbol? provider) => IsCompilation(ValueOf(provider));

    public static bool IsCompilation(ITypeSymbol? type) => RuleGuards.IsOrDerivesFrom(type, "Microsoft.CodeAnalysis.Compilation");

    private static bool IsLikely(TypeDeclarationSyntax type) =>
        IsListed(type) || type.Identifier.ValueText.EndsWith("Generator", StringComparison.Ordinal);

    private static bool IsListed(TypeDeclarationSyntax type) =>
        type.BaseList?.Types.Any(static listed => listed.Type.GetLastToken().ValueText is "IIncrementalGenerator" or "ISourceGenerator") is true;

    private static bool IsImplemented(ITypeSymbol? type) =>
        RuleGuards.IsOrDerivesFrom(type, "Microsoft.CodeAnalysis.IIncrementalGenerator") || RuleGuards.IsOrDerivesFrom(type, "Microsoft.CodeAnalysis.ISourceGenerator");
}
