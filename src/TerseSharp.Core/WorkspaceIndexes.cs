namespace TerseSharp.Core;

public readonly record struct IndexKey(int Generation, bool Trusted);

public sealed class WorkspaceIndexes(string root, WorkspaceSync sync) : IDisposable
{
    private readonly IndexSlot<XamlResourceGraph> xaml = new();
    private readonly IndexSlot<ResxIndex> resx = new();
    private readonly ResxStore resources = new();
    private readonly IndexSlot<ProjectFolders> projectFolders = new();
    private readonly IndexSlot<RegistrationIndex> registrations = new();
    private readonly IndexSlot<RazorIndex> razor = new();

    public ParsedDocumentCache Documents { get; } = new();

    internal GeneratedIndex Generated { get; } = new();

    internal SourceWordIndex Words => Generated.Words;

    internal LinkMemo Links { get; } = new();

    internal RazorRegistrationFacts Registered { get; } = new();

    internal OmittedIndex Omitted { get; } = new();

    internal InactiveIndex Inactive { get; } = new();

    internal SiblingMemo Siblings { get; } = new();

    private readonly TreeLedger tree = new(root);

    internal RestoreMemo Restored { get; } = new(root, sync);

    internal EvaluationMemo Evaluations { get; } = new(root, sync);

    public TreeTurn? TreeTurn() => Watching && tree.Turn() is { } turn && !Paths().HoldsLinks ? turn : null;

    public XamlResourceGraph Xaml() =>
        xaml.Get(Key(ChangeKind.Xaml), previous => XamlResourceGraph.Build(root, Documents, previous, WalkOrder.Of(Paths(), XamlDocument.IsXaml)));

    public ResxIndex Resx() =>
        resx.Get(Key(ChangeKind.Resx), _ => ResxIndex.Of(root, Documents, resources, WalkOrder.Of(Paths(), ResxIndex.IsResource)));

    internal ProjectFolders ProjectFolders() =>
        projectFolders.Get(new IndexKey(sync.Generation(ChangeKind.Files), Watching), _ => new ProjectFolders(root, Paths()));

    public Task<RegistrationIndex> RegistrationsAsync(
        LoadedWorkspace workspace,
        CancellationToken cancellationToken) =>
        registrations.GetAsync(
            Key(ChangeKind.Code),
            (_, token) => RegistrationIndex.OfAsync(workspace, token),
            cancellationToken);

    public Result<XamlDocument> Markup(string fullPath) =>
        Documents.Load(fullPath, ParsedDocumentCache.MarkupFactor, XamlDocument.Load);

    public string Describe() => string.Create(
    CultureInfo.InvariantCulture,
    $"index=xaml({Counters(xaml)} files={Size(xaml.Current?.FileCount)}) resx({Counters(resx)} families={Size(resx.Current?.Families.Count)}) code({Counters(registrations)} calls={Size(registrations.Current?.Count)}) razor({Counters(razor)} files={Size(razor.Current?.FileCount)}) paths({Counters(paths)} files={Size(paths.Current?.Count)}) markup({Counters(markup)}) documents={Documents.Count}/{ParsedDocumentCache.MaxDocuments} parses={Documents.Parses}");

    public void Dispose()
    {
        xaml.Dispose();
        resx.Dispose();
        registrations.Dispose();
        razor.Dispose();
        paths.Dispose();
        markup.Dispose();
        projectFolders.Dispose();
        Words.Dispose();
    }
    private IndexKey Key(ChangeKind kind) => new(sync.Generation(kind), Trusted);

    private bool Trusted => Watching && sync.PendingCount is 0;

    private bool Watching => sync.State is WatchState.Active && !sync.Reloading;

    private static string Counters<TIndex>(IndexSlot<TIndex> slot)
        where TIndex : class =>
        string.Create(CultureInfo.InvariantCulture, $"hit={slot.Hits} miss={slot.Misses}");

    private static string Size(int? count) =>
        count is { } known ? known.ToString(CultureInfo.InvariantCulture) : "-";

    public RazorIndex Razor() =>
        razor.Get(Key(ChangeKind.Razor), previous => RazorIndex.Build(WalkOrder.Of(Paths(), RazorFiles.IsAuthored), previous));

    private readonly IndexSlot<PathIndex> paths = new();

    public PathIndex Paths() =>
        paths.Get(new IndexKey(sync.Generation(ChangeKind.Files), Watching), Walked);

    internal bool ProvesContent => Watching;

    internal ContentWatch? Watch() => sync.Contents.Watch();

    private PathIndex Walked(PathIndex? previous) => sync.State is WatchState.Active
        ? sync.Contents.Follow(PathIndex.Rebuild(root, previous))
        : PathIndex.Build(root);

    public void Noticed(string fullPath)
    {
        if (WorkspaceFiles.IsTemporary(fullPath) || WorkspaceFiles.IsExcluded(fullPath, root))
            return;

        if (paths.Current is { } index && index.Contains(fullPath) == File.Exists(fullPath))
            return;

        sync.Bumped(ChangeKind.Files);
    }

    public WorkspaceMarkup MarkupFamilies() =>
    markup.Get(new IndexKey(sync.Generation(ChangeKind.Files), Watching), _ => new MarkupIndex(WorkspaceMarkup.Of(Paths()))).Families;

    private readonly IndexSlot<MarkupIndex> markup = new();
}

internal sealed class IndexSlot<TIndex> : IDisposable
    where TIndex : class
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private Published? published;
    private int hits;
    private int misses;

    public int Hits => Volatile.Read(ref hits);

    public int Misses => Volatile.Read(ref misses);

    public TIndex? Current => Volatile.Read(ref published)?.Index;

    public TIndex Get(IndexKey key, Func<TIndex?, TIndex> build)
    {
        var before = Volatile.Read(ref published);

        if (Serves(before, key))
            return Hit(before!);

        gate.Wait();

        try
        {
            var after = Volatile.Read(ref published);

            return Shared(before, after, key) ?? Publish(build(after?.Index), key);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<TIndex> GetAsync(
        IndexKey key,
        Func<TIndex?, CancellationToken, Task<TIndex>> build,
        CancellationToken cancellationToken)
    {
        var before = Volatile.Read(ref published);

        if (Serves(before, key))
            return Hit(before!);

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var after = Volatile.Read(ref published);

            return Shared(before, after, key)
                ?? Publish(await build(after?.Index, cancellationToken).ConfigureAwait(false), key);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();

    private TIndex Hit(Published entry)
    {
        Interlocked.Increment(ref hits);

        return entry.Index;
    }

    private TIndex? Shared(Published? before, Published? after, IndexKey key) =>
        after is not null && (key.Trusted ? Serves(after, key) : !ReferenceEquals(after, before))
            ? Hit(after)
            : null;

    private TIndex Publish(TIndex index, IndexKey key)
    {
        Interlocked.Increment(ref misses);
        Volatile.Write(ref published, new Published(index, key.Generation));

        return index;
    }

    private static bool Serves(Published? entry, IndexKey key) =>
        key.Trusted && entry is not null && entry.Generation == key.Generation;

    private sealed record Published(TIndex Index, int Generation);
}
