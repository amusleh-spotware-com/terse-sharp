using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DiffSymbolMemo
{
    private static readonly ConditionalWeakTable<IReadOnlyList<DiffHunk>, Mapped> Known = [];

    public static string? Find(IReadOnlyList<DiffHunk> hunks, Solution solution, DiffMapping mapping) =>
        Known.TryGetValue(hunks, out var last) && last.Mapping == mapping && last.Source.TryGetTarget(out var mapped) && ReferenceEquals(mapped, solution) ? last.Answer : null;

    public static string Kept(IReadOnlyList<DiffHunk> hunks, Solution solution, DiffMapping mapping, string answer)
    {
        Known.AddOrUpdate(hunks, new(new(solution), mapping, answer));

        return answer;
    }

    private sealed record Mapped(WeakReference<Solution> Source, DiffMapping Mapping, string Answer);
}
