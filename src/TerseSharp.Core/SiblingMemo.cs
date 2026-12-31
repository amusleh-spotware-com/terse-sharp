using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class SiblingMemo
{
    private Held? held;

    public IReadOnlyList<SiblingSolution>? Find(Moment moment) =>
        moment.Turn is not null && Volatile.Read(ref held) is { } known && known.Moment == moment ? known.Wider : null;

    public IReadOnlyList<SiblingSolution> Keep(Moment moment, string root, IReadOnlyList<SiblingSolution> wider)
    {
        if (moment.Turn is not null && wider.All(sibling => IsBelow(root, sibling)))
            Volatile.Write(ref held, new(moment, wider));

        return wider;
    }

    private static bool IsBelow(string root, SiblingSolution sibling) =>
        PathBoundary.Contains(root, sibling.SolutionPath) && sibling.MissingProjects.All(project => PathBoundary.Contains(root, project));

    internal readonly record struct Moment(TreeTurn? Turn, IReadOnlyList<ProjectId> Projects);

    private sealed record Held(Moment Moment, IReadOnlyList<SiblingSolution> Wider);
}
