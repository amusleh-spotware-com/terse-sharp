using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TestHelpers
{
    private const int Depth = 2;

    private static readonly ImmutableArray<string> Libraries =
        ["xunit", "nunit", "MSTest", "Microsoft.VisualStudio.TestPlatform", "FluentAssertions", "AwesomeAssertions", "Shouldly"];

    public static bool Check(MethodDeclarationSyntax method, IMethodSymbol test, RuleContext context) =>
        CallsCheck(method, context, Depth) || EndsWithCheck(test.ContainingType, context);

    private static bool CallsCheck(SyntaxNode scope, RuleContext context, int depth) =>
        depth > 0 && CalledFrom(scope, context).Any(body => TestMarkers.Asserts(body) || CallsCheck(body, context, depth - 1));

    private static IEnumerable<SyntaxNode> CalledFrom(SyntaxNode scope, RuleContext context) => ModelOf(scope.SyntaxTree, context) is { } model
        ? scope.DescendantNodes()
            .Where(static node => node is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax)
            .Select(call => model.GetSymbolInfo(call, context.Token).Symbol)
            .OfType<IMethodSymbol>()
            .Where(method => IsTestCode(method.ContainingAssembly, context))
            .SelectMany(static method => method.DeclaringSyntaxReferences)
            .Select(declared => declared.GetSyntax(context.Token))
        : [];

    private static SemanticModel? ModelOf(SyntaxTree tree, RuleContext context) => context.Model switch
    {
        { } model when model.SyntaxTree == tree => model,
        { } model when model.Compilation.ContainsSyntaxTree(tree) => model.Compilation.GetSemanticModel(tree),
        _ => null,
    };

    private static bool IsTestCode(IAssemblySymbol? assembly, RuleContext context) =>
        assembly is not null && (SymbolEqualityComparer.Default.Equals(assembly, context.Model?.Compilation.Assembly) || UsesLibrary(assembly));

    private static bool UsesLibrary(IAssemblySymbol assembly) => assembly.Modules
        .SelectMany(static module => module.ReferencedAssemblies)
        .Any(static reference => Libraries.Any(name => reference.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)));

    private static bool EndsWithCheck(INamedTypeSymbol type, RuleContext context)
    {
        for (var current = type; current is { DeclaringSyntaxReferences.IsEmpty: false }; current = current.BaseType)
        {
            if (current.DeclaringSyntaxReferences.SelectMany(declared => declared.GetSyntax(context.Token).ChildNodes()).Any(IsSharedCheck))
                return true;
        }

        return false;
    }

    private static bool IsSharedCheck(SyntaxNode member) =>
        (member is FieldDeclarationSyntax or ConstructorDeclarationSyntax || IsTeardown(member)) && TestMarkers.Asserts(member);

    private static bool IsTeardown(SyntaxNode member) => member is MethodDeclarationSyntax method
        && (method.Identifier.ValueText.StartsWith("Dispose", StringComparison.Ordinal) || method.AttributeLists.SelectMany(static list => list.Attributes).Any(IsEnding));

    private static bool IsEnding(AttributeSyntax attribute) =>
        attribute.Name.ToString() is var name && (name.Contains("TearDown", StringComparison.Ordinal) || name.Contains("Cleanup", StringComparison.Ordinal));
}
