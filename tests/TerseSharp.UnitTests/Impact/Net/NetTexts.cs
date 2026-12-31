using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetTexts
{
    public static async Task<string> ReadAsync(Document document) => (await document.GetTextAsync(TestContext.Current.CancellationToken)).ToString();

    public static Task<Solution?> ChangedAsync(Solution solution, NetShape shape) => ChangedAsync(solution, shape, NetSolution.PathOf(shape.Path));

    public static async Task<Solution?> ChangedAsync(Solution solution, NetShape shape, string path)
    {
        var held = solution.GetDocumentIdsWithFilePath(path);
        var text = held is [var first, ..] && solution.GetDocument(first) is { } document ? await ReadAsync(document) : string.Empty;

        return Text(text, shape) is { } edited && !string.Equals(edited, text, StringComparison.Ordinal) ? Written(solution, path, edited) : null;
    }

    public static Solution Written(Solution solution, string path, string text)
    {
        var held = solution.GetDocumentIdsWithFilePath(path);

        if (text.Length is 0)
            return solution.RemoveDocuments(held);

        if (held is [])
            return Added(solution, path, text);

        return held.Aggregate(solution, (current, id) => current.WithDocumentText(id, SourceText.From(text)));
    }

    public static string Difference(string before, string after)
    {
        var start = before.AsSpan().CommonPrefixLength(after);
        var end = 0;

        while (end < Math.Min(before.Length, after.Length) - start && before[^(end + 1)] == after[^(end + 1)])
            end++;

        return ("'" + before[start..^end] + "' -> '" + after[start..^end] + "'").ReplaceLineEndings(" ");
    }

    private static Solution Added(Solution solution, string path, string text)
    {
        var project = solution.Projects.First(project => path.StartsWith(Path.Combine(NetSolution.Root, project.Name) + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        return solution.AddDocument(DocumentId.CreateNewId(project.Id), Path.GetFileName(path), SourceText.From(text), filePath: path);
    }

    private static string? Text(string text, NetShape shape) => (shape.Old, shape.New) switch
    {
        ("", var arrived) => text.Length is 0 ? arrived : string.Empty,
        (var gone, "") when text.Length is 0 => gone,
        var (old, edited) when Once(text, old) => text.Replace(old, edited, StringComparison.Ordinal),
        (var old, { Length: > 0 } edited) when Once(text, edited) => text.Replace(edited, old, StringComparison.Ordinal),
        _ => null,
    };

    private static bool Once(string text, string part) =>
        text.IndexOf(part, StringComparison.Ordinal) is >= 0 and var first && text.IndexOf(part, first + 1, StringComparison.Ordinal) < 0;

    public static async Task<string> ShownAsync(SolutionChange change)
    {
        List<string> shown = [with(change.Changed.Count)];

        foreach (var id in change.Changed)
        {
            var before = change.Before.GetDocument(id) is { } held ? await ReadAsync(held) : string.Empty;
            var after = change.After.GetDocument(id) is { } edited ? await ReadAsync(edited) : string.Empty;

            shown.Add(id.ProjectId + "\n--- before\n" + before + "+++ after\n" + after);
        }

        return string.Join('\n', shown);
    }
}
