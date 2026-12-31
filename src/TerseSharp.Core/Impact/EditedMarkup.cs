using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal static class EditedMarkup
{
    public static DocumentId[] With(SolutionChange change) =>
        [.. change.Changed, .. change.After.GetChanges(change.Before).GetProjectChanges().SelectMany(Pages)];

    private static IEnumerable<DocumentId> Pages(ProjectChanges project) =>
        project.GetChangedAdditionalDocuments().Concat(project.GetAddedAdditionalDocuments()).Concat(project.GetRemovedAdditionalDocuments());
}
