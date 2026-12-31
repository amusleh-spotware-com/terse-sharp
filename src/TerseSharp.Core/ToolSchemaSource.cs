using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public sealed record DeclaredTool(string Name, int Basis, int Parameters);

public static class ToolSchemaSource
{
    private const string ToolAttribute = "McpServerTool";
    private const string Token = nameof(CancellationToken);

    private static readonly string[] AttributeWords = [ToolAttribute, ToolAttribute + "Attribute"];
    private static readonly string[] AliasWords = ["global", "using", Token];

    public static Task<IReadOnlyList<DeclaredTool>> DeclaredAsync(Solution solution, CancellationToken cancellationToken) =>
        DeclaredAsync(solution.Projects.SelectMany(static project => project.Documents), static project => new(project.Documents), cancellationToken);

    public static Task<IReadOnlyList<DeclaredTool>> DeclaredAsync(Document document, CancellationToken cancellationToken) =>
        DeclaredAsync([document], static project => new(project.Documents), cancellationToken);

    public static async Task<IReadOnlyList<DeclaredTool>> DeclaredAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        var solution = workspace.Solution;
        var candidates = await WordHolders.OfAsync(workspace, solution, AttributeWords, cancellationToken).ConfigureAwait(false);
        var words = await workspace.Indexes.Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        var aliasing = words.Table.Named(AliasWords);

        return await DeclaredAsync(candidates, project => new(Aliasing(project, words, aliasing)), cancellationToken).ConfigureAwait(false);
    }

    private static IEnumerable<Document> Aliasing(Project project, SolutionWords words, WordSet wanted) => wanted.Ids.Length == AliasWords.Length
        ? words.Selected(project.Id, wanted, static (file, names) => file.IsOpaque || names.All(file.Ids)).Select(project.GetDocument).OfType<Document>()
        : [];

    private static async Task<IReadOnlyList<DeclaredTool>> DeclaredAsync(IEnumerable<Document> documents, Func<Project, TokenAliases> aliasesOf, CancellationToken cancellationToken)
    {
        List<DeclaredTool> declared = [];
        Dictionary<ProjectId, TokenAliases> aliases = [];

        foreach (var document in documents)
        {
            if (!aliases.TryGetValue(document.Project.Id, out var known))
                aliases[document.Project.Id] = known = aliasesOf(document.Project);

            await CollectAsync(document, declared, known, cancellationToken).ConfigureAwait(false);
        }

        return declared;
    }

    private static async Task CollectAsync(Document document, List<DeclaredTool> declared, TokenAliases aliases, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return;

        LazyConstants? constants = null;

        foreach (var method in root.DescendantNodes(static node => node is BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax or not MemberDeclarationSyntax).OfType<MethodDeclarationSyntax>())
        {
            if (Attribute(method.AttributeLists, ToolAttribute) is not { } tool)
                continue;

            constants ??= new LazyConstants(document, TokenAliases.IsIn(root, isGlobal: false) || await aliases.IsGlobalAsync(cancellationToken).ConfigureAwait(false));

            if (await DeclaredAsync(method, tool, constants, cancellationToken).ConfigureAwait(false) is { } found)
                declared.Add(found);
        }
    }

    private static async ValueTask<DeclaredTool?> DeclaredAsync(MethodDeclarationSyntax method, AttributeSyntax tool, LazyConstants constants, CancellationToken cancellationToken)
    {
        if (Named(tool, "Name") is not { } named || await constants.TextAsync(named, cancellationToken).ConfigureAwait(false) is not { Length: > 0 } name)
            return null;

        var basis = name.Length + await DescribedAsync(method.AttributeLists, constants, cancellationToken).ConfigureAwait(false);
        var parameters = 0;

        foreach (var parameter in method.ParameterList.Parameters)
        {
            if (await constants.IsTokenAsync(parameter, cancellationToken).ConfigureAwait(false))
                continue;

            basis += parameter.Identifier.ValueText.Length + await DescribedAsync(parameter.AttributeLists, constants, cancellationToken).ConfigureAwait(false);
            parameters++;
        }

        return new DeclaredTool(name, basis, parameters);
    }

    private static ExpressionSyntax? Named(AttributeSyntax attribute, string argument)
    {
        foreach (var candidate in attribute.ArgumentList?.Arguments ?? default)
        {
            if (string.Equals(candidate.NameEquals?.Name.Identifier.ValueText, argument, StringComparison.Ordinal))
                return candidate.Expression;
        }

        return null;
    }

    private static async ValueTask<int> DescribedAsync(SyntaxList<AttributeListSyntax> lists, LazyConstants constants, CancellationToken cancellationToken) =>
        Attribute(lists, "Description") is { ArgumentList.Arguments: [var text, ..] }
            && await constants.TextAsync(text.Expression, cancellationToken).ConfigureAwait(false) is { } value
                ? value.Length
                : 0;

    private static AttributeSyntax? Attribute(SyntaxList<AttributeListSyntax> lists, string name)
    {
        foreach (var list in lists)
        {
            foreach (var attribute in list.Attributes)
            {
                if (Matches(attribute.Name, name))
                    return attribute;
            }
        }

        return null;
    }

    private static bool Matches(NameSyntax syntax, string name)
    {
        var simple = syntax switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax plain => plain.Identifier.ValueText,
            _ => string.Empty,
        };

        return simple.StartsWith(name, StringComparison.Ordinal)
            && (simple.Length == name.Length || simple.AsSpan(name.Length).SequenceEqual("Attribute"));
    }
}
