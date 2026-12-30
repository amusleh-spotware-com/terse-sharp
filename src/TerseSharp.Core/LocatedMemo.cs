using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record LocatedKey(SolutionWords Words, string Query, Project[] Projects)
{
    private readonly bool[] isCompiled = Array.ConvertAll(Projects, static project => project.TryGetCompilation(out _));

    public bool Answers(LocatedKey asked) => ReferenceEquals(Words, asked.Words)
        && string.Equals(Query, asked.Query, StringComparison.Ordinal)
        && Projects.AsSpan().SequenceEqual(asked.Projects)
        && isCompiled.AsSpan().SequenceEqual(asked.isCompiled);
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
