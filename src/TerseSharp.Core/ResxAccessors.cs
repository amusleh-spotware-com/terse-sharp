using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class ResxAccessors(WorkspaceIndexes indexes, string key, string[] resourceClasses)
{
    public static async Task<Project[]> ProjectsAsync(LoadedWorkspace workspace, string key, IReadOnlySet<string> resourceClasses, CancellationToken cancellationToken)
    {
        Project[] projects = [.. workspace.Solution.Projects];
        var owning = Owning(workspace, projects, key);
        var declaring = await new ResxAccessors(workspace.Indexes, key, [.. resourceClasses]).DeclaringAsync(workspace.Solution, projects.Except(owning), cancellationToken).ConfigureAwait(false);

        return Array.FindAll(projects, project => owning.Contains(project) || declaring.Contains(project));
    }

    private static HashSet<Project> Owning(LoadedWorkspace workspace, Project[] projects, string key)
    {
        var index = workspace.Indexes.Resx();
        var neutral = index.Entries(index.Families.Select(static family => family.Neutral));
        string[] declaring = [.. index.Families.Where((_, at) => Array.Exists(neutral[at].All, entry => string.Equals(entry.Name, key, StringComparison.Ordinal))).Select(static family => family.Neutral.Path)];

        return [.. projects.Where(project => Path.GetDirectoryName(project.FilePath) is { } directory && Array.Exists(declaring, path => PathBoundary.Contains(directory, path)))];
    }

    private async Task<HashSet<Project>> DeclaringAsync(Solution solution, IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        var written = await indexes.Generated.ReadAsync(solution, [], cancellationToken).ConfigureAwait(false);
        var naming = written.Table.Named(key);
        var keyed = await WhereAsync(projects, (project, token) => DeclaresAsync(project, written, naming, token), cancellationToken).ConfigureAwait(false);
        var documents = await indexes.Generated.ReadAsync(solution, keyed, cancellationToken).ConfigureAwait(false);
        var classes = new ExactName(indexes.Words.Written, documents, resourceClasses);

        return [.. await WhereAsync(keyed, classes.IsInAsync, cancellationToken).ConfigureAwait(false)];
    }

    private static async Task<Project[]> WhereAsync(IEnumerable<Project> projects, Func<Project, CancellationToken, ValueTask<bool>> isWanted, CancellationToken cancellationToken)
    {
        Project[] asked = [.. projects];
        var wanted = new bool[asked.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, asked.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => wanted[index] = await isWanted(asked[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. asked.Where((_, index) => wanted[index])];
    }

    private async ValueTask<bool> DeclaresAsync(Project project, NamedDocuments documents, WordSet naming, CancellationToken cancellationToken)
    {
        if (project.Language is not LanguageNames.CSharp)
            return project.SupportsCompilation;

        foreach (var document in documents.Holding(project, naming))
        {
            var written = await indexes.Words.Written.OfAsync(document, cancellationToken).ConfigureAwait(false);

            if (IsWritten(written.Ids, naming, documents.Table)
                && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root
                && root.DescendantNodes().Any(Names))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsWritten(int[] declared, WordSet naming, WordTable table) =>
        naming.Meets(declared) || Array.Exists(declared, id => !naming.Knows(id) && table[id].Equals(key, StringComparison.Ordinal));

    private bool Names(SyntaxNode node) => node switch
    {
        PropertyDeclarationSyntax property => property.Identifier.ValueText == key,
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field => field.Identifier.ValueText == key,
        _ => false,
    };
}
