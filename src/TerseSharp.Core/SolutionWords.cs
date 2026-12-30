using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class SolutionWords(Solution solution, WordTable table, FrozenDictionary<ProjectId, ProjectWords> projects)
{
    private readonly WeakReference<Solution> source = new(solution);

    public WordTable Table => table;

    public object Documents { get; init; } = new();

    public FrozenDictionary<ProjectId, ProjectWords> Projects => projects;

    public bool Answers(Solution asked) => ReferenceEquals(asked, Source);

    public Solution? Source => source.TryGetTarget(out var held) ? held : null;

    public DocumentId[] Holding(ProjectId project, WordSet wanted) =>
        projects.TryGetValue(project, out var held) ? held.Holding(wanted) : [];

    public DocumentId[] Selected<TWanted>(ProjectId project, TWanted wanted, Func<FileWords, TWanted, bool> isWanted) =>
        projects.TryGetValue(project, out var held) ? held.Selected(wanted, isWanted) : [];

    public DocumentId[] Conditional(ProjectId project, WordSet? wanted) =>
        Selected(project, wanted, static (file, words) => file.HasCondition && (words is null || file.MayHold(words)));

    public DocumentId[] Explicit(ProjectId project) => Selected(project, 0, static (file, _) => file.HasExplicitName);

    public DocumentId[] Aliasing(ProjectId project, string type) => table.Named("global", "using", type) is { Ids.Length: 3 } wanted
        ? Selected(project, wanted, static (file, words) => file.IsOpaque || words.All(file.Ids))
        : [];
}
