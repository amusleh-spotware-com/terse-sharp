using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class KnownInterfaces
{
    public static async Task<HashSet<string>> BesideAsync(Document document, SyntaxNode root, CancellationToken cancellationToken)
    {
        HashSet<string> known = [with(StringComparer.Ordinal)];

        foreach (var name in Bases(root).Distinct(StringComparer.Ordinal))
        {
            var simple = name[(name.LastIndexOf('.') + 1)..];

            foreach (var candidate in document.Project.Documents.Where(other => IsNamedAfter(other, simple)))
            {
                if (await candidate.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } declaring && Declares(declaring, name))
                    known.Add(name);
            }
        }

        return known;
    }

    public static bool AreAll(BaseListSyntax bases, IReadOnlySet<string> known) =>
        bases.Types.All(declared => Qualified(declared) is { } name && known.Contains(name));

    private static IEnumerable<string> Bases(SyntaxNode root) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
        .OfType<ClassDeclarationSyntax>()
        .SelectMany(static type => type.BaseList?.Types ?? [])
        .Select(Qualified)
        .OfType<string>();

    private static string? Qualified(BaseTypeSyntax declared) =>
        declared is { Type: IdentifierNameSyntax name, Parent.Parent: { Parent: BaseNamespaceDeclarationSyntax } type } ? Spaced(type) + "." + name.Identifier.ValueText : null;

    private static bool Declares(SyntaxNode root, string name) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
        .OfType<InterfaceDeclarationSyntax>()
        .Any(type => type.TypeParameterList is null && string.Equals(Spaced(type) + "." + type.Identifier.ValueText, name, StringComparison.Ordinal));

    private static string Spaced(SyntaxNode type) =>
        string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(static space => space.Name.ToString()));

    private static bool IsNamedAfter(Document document, string simple) =>
        document.Name.Length == simple.Length + ".cs".Length && document.Name.StartsWith(simple, StringComparison.Ordinal) && document.Name.EndsWith(".cs", StringComparison.Ordinal);
}
