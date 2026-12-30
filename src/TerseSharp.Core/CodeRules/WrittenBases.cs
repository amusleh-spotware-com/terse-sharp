using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record WrittenBases(FrozenSet<string> Names, ILookup<string, string> Aliases)
{
    private static readonly ConditionalWeakTable<SyntaxNode, WrittenBases> Read = [];

    public static bool Hold(Project project, string name)
    {
        WrittenBases[] written = [.. Parsed(project)];

        return written.Any(bases => bases.Names.Contains(name))
            || written.SelectMany(bases => bases.Aliases[name]).Any(alias => written.Any(bases => bases.Names.Contains(alias)));
    }

    private static IEnumerable<WrittenBases> Parsed(Project project)
    {
        foreach (var document in project.Documents)
        {
            if (document.TryGetSyntaxRoot(out var root))
                yield return Read.GetValue(root, From);
        }
    }

    private static WrittenBases From(SyntaxNode root) => new(
        root.DescendantNodes(static node => node is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax))
            .SelectMany(Based)
            .ToFrozenSet(StringComparer.Ordinal),
        root.DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Select(static directive => (Target: Named(directive.NamespaceOrType), Alias: directive.Alias?.Name.Identifier.ValueText ?? string.Empty))
            .Where(static pair => pair.Alias.Length > 0)
            .ToLookup(static pair => pair.Target, static pair => pair.Alias, StringComparer.Ordinal));

    private static IEnumerable<string> Based(SyntaxNode node) => node switch
    {
        BaseTypeSyntax written => [Named(written.Type)],
        TypeConstraintSyntax constraint => [Named(constraint.Type)],
        _ => [],
    };

    private static string Named(TypeSyntax type) => type switch
    {
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        NullableTypeSyntax nullable => Named(nullable.ElementType),
        _ => string.Empty,
    };
}
