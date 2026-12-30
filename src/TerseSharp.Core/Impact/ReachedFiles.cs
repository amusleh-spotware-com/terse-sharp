using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class ReachedFiles(IEnumerable<SearchedFile> files)
{
    private readonly ILookup<ProjectId, SearchedFile> byProject = files.ToLookup(static file => file.Project);

    public DocumentId[] Documents(ProjectId project) => [.. byProject[project].Select(static file => file.Document?.Id).OfType<DocumentId>()];

    public SyntaxTree[] Generated(ProjectId project) => [.. byProject[project].Select(static file => file.Generated).OfType<SyntaxTree>()];
}
