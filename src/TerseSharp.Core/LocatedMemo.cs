using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record LocatedKey(NamedDocuments Documents, string Query, Project[] Projects)
{
    private readonly (bool IsCompiled, bool IsRead)[] states = Array.ConvertAll(Projects, project => (project.TryGetCompilation(out _), Documents.IsRead(project)));

    public bool Answers(LocatedKey asked) => ReferenceEquals(Documents.Words, asked.Documents.Words)
        && string.Equals(Query, asked.Query, StringComparison.Ordinal)
        && Projects.AsSpan().SequenceEqual(asked.Projects)
        && states.AsSpan().SequenceEqual(asked.states);
}

internal static class LocatedMemo
{
    private static readonly ConditionalWeakTable<Solution, Last> Known = [];

    public static LocatedMatches[]? Find(Solution solution, LocatedKey key) =>
        Known.TryGetValue(solution, out var last) && last.Key.Answers(key) ? last.Found : null;

    public static LocatedMatches[] Kept(Solution solution, LocatedKey key, LocatedMatches[] found)
    {
        Known.AddOrUpdate(solution, new(key, found));

        return found;
    }

    private sealed record Last(LocatedKey Key, LocatedMatches[] Found);
}
