using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class ResxAccessors
{
    public static async Task<Project[]> ProjectsAsync(LoadedWorkspace workspace, string key, CancellationToken cancellationToken)
    {
        Project[] projects = [.. workspace.Solution.Projects];
        var declares = new bool[projects.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => declares[index] = await DeclaresAsync(projects[index], key, token).ConfigureAwait(false)).ConfigureAwait(false);

        var owning = Owning(workspace, projects, key);

        return [.. projects.Where((project, index) => declares[index] || owning.Contains(project))];
    }

    private static Project[] Owning(LoadedWorkspace workspace, Project[] projects, string key)
    {
        var index = workspace.Indexes.Resx();
        string[] declaring = [.. index.Families.Where(family => index.Entries(family.Neutral).Any(entry => string.Equals(entry.Name, key, StringComparison.Ordinal))).Select(family => family.Neutral.Path)];

        return Array.FindAll(projects, project => Path.GetDirectoryName(project.FilePath) is { } directory && Array.Exists(declaring, path => PathBoundary.Contains(directory, path)));
    }

    private static async ValueTask<bool> DeclaresAsync(Project project, string key, CancellationToken cancellationToken)
    {
        if (project.Language is not LanguageNames.CSharp)
            return project.SupportsCompilation;

        foreach (var document in project.Documents)
        {
            var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

            if (text.ToString().Contains(key, StringComparison.Ordinal)
                && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root
                && root.DescendantNodes().Any(node => Names(node, key)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Names(SyntaxNode node, string key) => node switch
    {
        PropertyDeclarationSyntax property => property.Identifier.ValueText == key,
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field => field.Identifier.ValueText == key,
        _ => false,
    };
}
