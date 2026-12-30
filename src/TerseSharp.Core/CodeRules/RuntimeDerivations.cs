using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RuntimeDerivations
{
    private static readonly ConditionalWeakTable<SyntaxNode, FrozenSet<string>> Mocked = [];

    public static bool IsDerived(INamedTypeSymbol type, RuleContext context) =>
        Derivations.IsExtended(type, context) || type.GetMembers().Any(IsBenchmark) || IsMocked(type, context);

    public static bool IsMocked(INamedTypeSymbol type, RuleContext context) =>
        context.Project is { } owner
        && Derivations.Dependents(owner).Append(context.Edited ?? owner).Any(project => Mocks(project, type.Name) && TestScope.IsTest(project));

    private static bool IsBenchmark(ISymbol member) =>
        member.GetAttributes().Any(static attribute => attribute.AttributeClass is { Name: "BenchmarkAttribute" });

    private static bool Mocks(Project project, string name) =>
        NamingProjects.CanName(project, name) && project.Documents.Any(document => document.TryGetSyntaxRoot(out var root) && Mocked.GetValue(root, Named).Contains(name));

    private static FrozenSet<string> Named(SyntaxNode root) => root
        .DescendantNodes()
        .OfType<GenericNameSyntax>()
        .Where(static name => name.Identifier.ValueText is "Mock" or "For" or "ForPartsOf" or "Fake")
        .SelectMany(static name => name.TypeArgumentList.Arguments)
        .Select(static argument => argument is QualifiedNameSyntax qualified ? qualified.Right : argument)
        .OfType<SimpleNameSyntax>()
        .Select(static argument => argument.Identifier.ValueText)
        .ToFrozenSet(StringComparer.Ordinal);
}
