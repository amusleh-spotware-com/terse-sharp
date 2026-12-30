using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class NamedDocuments(SolutionWords words, FrozenDictionary<ProjectId, GeneratedWords[]> generated)
{
    public SolutionWords Words => words;

    public WordTable Table => words.Table;

    public bool IsRead(Project project) => generated.ContainsKey(project.Id);

    public IEnumerable<Document> Holding(Project project, WordSet wanted) =>
        Selected(project, wanted, static (file, names) => file.MayHold(names));

    public IEnumerable<Document> Explicit(Project project) => Selected(project, 0, static (file, _) => file.HasExplicitName);

    public IEnumerable<Document> Aliasing(Project project, string type) => Table.Named("global", "using", type) is { Ids.Length: 3 } wanted
        ? Selected(project, wanted, static (file, names) => file.IsOpaque || names.All(file.Ids))
        : Selected(project, 0, static (file, _) => file.IsOpaque);

    public IEnumerable<Document> Selected<TWanted>(Project project, TWanted wanted, Func<FileWords, TWanted, bool> isWanted) =>
    [
        .. words.Selected(project.Id, wanted, isWanted).Select(project.GetDocument).OfType<Document>(),
        .. (generated.GetValueOrDefault(project.Id) ?? []).Where(entry => isWanted(entry.Words, wanted)).Select(static entry => entry.Document),
    ];
}
