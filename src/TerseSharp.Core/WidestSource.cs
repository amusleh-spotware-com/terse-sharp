using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class WidestSource
{
    private const long Missing = -1;

    private static readonly SettledMemo<Measured> Known = new();

    public static Document? Of(LoadedWorkspace workspace) =>
        (Known.Find(workspace) ?? Measure(workspace)).Id is { } id ? workspace.Solution.GetDocument(id) : null;

    private static Measured Measure(LoadedWorkspace workspace)
    {
        var moment = Known.Before(workspace);

        return Known.Keep(moment, new(Longest(moment.Solution, workspace.Root)));
    }

    private static DocumentId? Longest(Solution solution, string root)
    {
        Document[] sources = [.. solution.Projects.SelectMany(static project => project.Documents).Where(static document => document.FilePath is { Length: > 0 }).DistinctBy(static document => document.FilePath, StringComparer.Ordinal)];
        var lengths = new long[sources.Length];

        Parallel.For(0, sources.Length, index => lengths[index] = Length(root, sources[index].FilePath));

        var longest = lengths.Length is 0 ? Missing : lengths.AsSpan().Max();

        return longest is Missing ? null : sources[Array.IndexOf(lengths, longest)].Id;
    }

    private static long Length(string root, string? path) =>
        path is not null && SourceFile.IsCSharp(path) && !GeneratedCode.IsGenerated(root, path) ? OnDisk(path) : Missing;

    private static long OnDisk(string path)
    {
        if (FileProof.Of(path) is { IsProven: true, Length: var length })
            return length;

        var file = new FileInfo(path);

        return file.Exists ? file.Length : Missing;
    }

    private sealed record Measured(DocumentId? Id);
}
