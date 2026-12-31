using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace TerseSharp.Core;

internal readonly record struct ListingShape(string Glob, int MaxResults, string? Name, int Depth, bool Chosen, string? Exclude);

internal static class TrackedListings
{
    private const int MostListings = 16;

    private static readonly ConditionalWeakTable<IReadOnlySet<string>, Listed> Known = [];

    public static string Of(IReadOnlySet<string> tracked, PathIndex paths, ListingShape shape, Func<string> list)
    {
        var listed = Known.GetValue(tracked, _ => new(paths));

        if (!ReferenceEquals(listed.Paths, paths))
        {
            listed = new(paths);
            Known.AddOrUpdate(tracked, listed);
        }

        if (listed.Answers.TryGetValue(shape, out var known))
            return known;

        var answer = list();

        if (listed.Answers.Count < MostListings)
            listed.Answers[shape] = answer;

        return answer;
    }

    private sealed record Listed(PathIndex Paths)
    {
        public ConcurrentDictionary<ListingShape, string> Answers { get; } = new();
    }
}
