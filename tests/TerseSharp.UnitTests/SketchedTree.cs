using TerseSharp.Core;

namespace TerseSharp.UnitTests;

internal sealed class SketchedTree : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    public SketchedTree(string root)
    {
        Root = root;
        Sync = new WorkspaceSync(root, default);
        Sync.Watching();
        Indexes = new WorkspaceIndexes(root, Sync);
    }

    public string Root { get; }

    public WorkspaceSync Sync { get; }

    public WorkspaceIndexes Indexes { get; }

    public Task<string> SearchAsync(TextSearchRequest request) =>
        TextSearchService.SearchIndexedAsync(Indexes, Root, request, null, TestContext.Current.CancellationToken);

    public Task<string> SearchAsync(string literal) => SearchAsync(new TextSearchRequest([literal], "*", Regex: false, MaxResults: 100));

    public ContentSketch? Sketch(string relativePath) => Slot(relativePath)?.Current;

    public ContentSlot? Slot(string relativePath)
    {
        foreach (var path in Indexes.Paths().Paths)
        {
            if (path.RelativePath.Equals(relativePath, StringComparison.Ordinal))
                return path.Slot;
        }

        return null;
    }

    public async Task SketchedAsync(params string[] relativePaths)
    {
        using var limit = new CancellationTokenSource(Limit);

        while (Array.Exists(relativePaths, path => Sketch(path) is null))
        {
            await SearchAsync("text no file of the tree holds");
            await Task.Delay(Pause, limit.Token);
        }
    }

    public void Dispose()
    {
        Indexes.Dispose();
        Sync.Dispose();
    }
}
