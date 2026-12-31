using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ReachedFiles(IEnumerable<SearchedFile> files)
{
    private readonly ILookup<ProjectId, SearchedFile> byProject = files.ToLookup(static file => file.Project);

    public ReachedFiles Without(IReadOnlyList<DocumentId> changed) =>
        new(byProject.SelectMany(static file => file).Where(file => file.Document is not { Id: var id } || !changed.Contains(id)));

    public DocumentId[] Documents(ProjectId project) => [.. byProject[project].Select(static file => file.Document?.Id).OfType<DocumentId>()];

    public SyntaxTree[] Generated(ProjectId project) => [.. byProject[project].Select(static file => file.Generated).OfType<SyntaxTree>()];
}
