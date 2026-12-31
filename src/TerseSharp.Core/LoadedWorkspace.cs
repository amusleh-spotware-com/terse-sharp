using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace : IDisposable
{
    private const int HistoryDepth = 10;

    private readonly MSBuildWorkspace workspace;
    private readonly List<HistoryEntry> history = [];
    private readonly Lock historyGate = new();
    private readonly Lock leaseGate = new();
    private readonly WriteLedger writes = new();
    private readonly WorkspaceWatcher watcher;
    private readonly Lazy<string> lineEnding;

    private int leases;
    private bool retired;
    private string? dropped;

    internal LoadedWorkspace(MSBuildWorkspace workspace, WorkspaceLoadResult load, GitContext git, WorkspaceSeed seed)
    {
        this.workspace = workspace;
        Load = load;
        Git = git;
        Root = Path.GetDirectoryName(Path.GetFullPath(load.SolutionPath)) ?? load.SolutionPath;
        LastUsedUtc = DateTimeOffset.UtcNow;
        LoadedUtc = DateTimeOffset.UtcNow;
        ChangedSinceUtc = seed.ChangedSinceUtc ?? LoadedUtc;
        Solution = Forked();
        dropped = seed.UndoNote;
        history.AddRange(Carried(Solution, seed.History));
        Sync = new WorkspaceSync(Root, seed.Generations);
        Indexes = new WorkspaceIndexes(Root, Sync);
        watcher = WorkspaceWatcher.Create(Root, ProjectDirectories(), Sync, seed.Watch);
        lineEnding = new Lazy<string>(() => DetectLineEnding(SourceSample() ?? load.SolutionPath));
    }

    public WorkspaceLoadResult Load { get; }

    public GitContext Git { get; }

    public string Root { get; }

    public WorkspaceSync Sync { get; }

    public WorkspaceIndexes Indexes { get; }

    public RealizationCrowd Realizing { get; } = new();

    public string SolutionPath => Load.SolutionPath;

    public string LineEnding => lineEnding.Value;

    public DateTimeOffset LastUsedUtc { get; internal set; }

    public DateTimeOffset LoadedUtc { get; }

    public DateTimeOffset ChangedSinceUtc { get; }

    public Solution Solution { get; private set; }

    public void Touch(bool semantic = true)
    {
        LastUsedUtc = DateTimeOffset.UtcNow;

        lock (leaseGate)
        {
            if (!semantic)
                return;

            warmPending |= CompilationsDropped;
            noticeForThisCall = droppedNotice;
            droppedNotice = false;
            CompilationsDropped = false;
        }
    }

    public bool TakeDroppedNotice()
    {
        lock (leaseGate)
        {
            var notice = noticeForThisCall || droppedNotice;

            noticeForThisCall = false;
            droppedNotice = false;

            return notice;
        }
    }

    private bool noticeForThisCall;
    private bool droppedNotice;

    public bool Contains(string path) => PathBoundary.Contains(Root, path) || InsideAProject(path);

    private bool InsideAProject(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            return false;

        foreach (var directory in ProjectDirectories())
        {
            if (PathBoundary.Contains(directory, path))
                return true;
        }

        return false;
    }

    public IReadOnlyList<string> FoldersOutsideTheRoot => ProjectDirectories();

    private string[] ProjectDirectories()
    {
        var solution = Solution;

        if (projectDirectories is { } cached && ReferenceEquals(cached.Solution, solution))
            return cached.Directories;

        string[] candidates = [.. solution.Projects
            .Select(project => Path.GetDirectoryName(project.FilePath))
            .OfType<string>()
            .Where(directory => !PathBoundary.Contains(Root, directory))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
        string[] outermost = [.. candidates.Where(directory => !Array.Exists(candidates, other => other != directory && PathBoundary.Contains(other, directory)))];

        projectDirectories = new ProjectDirectorySnapshot(solution, outermost);

        return outermost;
    }

    private ProjectDirectorySnapshot? projectDirectories;

    private sealed record ProjectDirectorySnapshot(Solution Solution, string[] Directories);

    public WorkspaceLease Lease()
    {
        lock (leaseGate)
            leases++;

        return new WorkspaceLease(this);
    }

    public void MarkRead() => writes.MarkRead();

    public string[] TakeOvertaken() => writes.TakeOvertaken();

    private void Interrupted()
    {
        var before = Solution;

        Sync.Disturb();
        Solution = Forked();

        foreach (var path in Paths(before, Solution, static change => change.GetAddedDocuments()))
            Sync.Notice(path);
    }

    private static IEnumerable<string> ChangedPaths(Solution before, Solution after) =>
        Paths(before, after, static change => change.GetChangedDocuments());

    private static IEnumerable<string> Paths(Solution before, Solution after, Func<ProjectChanges, IEnumerable<DocumentId>> selected) =>
        after.GetChanges(before)
            .GetProjectChanges()
            .SelectMany(selected)
            .Select(id => after.GetDocument(id)?.FilePath)
            .OfType<string>();

    public Task<bool> TryApplyAsync(Solution solution, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken) =>
        TryApplyAsync(solution, changed, [], cancellationToken);

    internal async Task<bool> TryApplyAsync(
        Solution solution,
        IReadOnlyList<DocumentId> changed,
        MarkupRevision[] markup,
        CancellationToken cancellationToken)
    {
        var before = workspace.CurrentSolution;
        var rebased = await RebasedAsync(before, solution, changed, cancellationToken).ConfigureAwait(false);
        var entry = (await CaptureAsync(before, changed, cancellationToken).ConfigureAwait(false)) with { Markup = markup, Created = await CreatedFile.ReadAsync(before, rebased, changed, cancellationToken).ConfigureAwait(false) };
        var added = AddedByProject(before, solution, changed);
        var snapshots = new List<ProjectSnapshot>(added.Count);

        await using var gate = await ProjectFileGate.EnterAsync(ProjectPaths(solution, added), cancellationToken).ConfigureAwait(false);

        try
        {
            await SnapshotsAsync(snapshots, solution, added, cancellationToken).ConfigureAwait(false);
            await Sync.StampUnseenAsync(this, entry.Documents, cancellationToken).ConfigureAwait(false);

            using var write = await ReservedAsync(OwnOf(before, rebased, snapshots, added.Count), cancellationToken).ConfigureAwait(false);

            return write is not null && Landed(new(before, solution, rebased, write), entry, changed);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Sync.Bumped(ChangeKind.Files);

            return false;
        }
        finally
        {
            await RestoredAsync(snapshots).ConfigureAwait(false);
        }
    }

    private static Dictionary<ProjectId, List<string>> AddedByProject(
        Solution before,
        Solution after,
        IReadOnlyList<DocumentId> changed)
    {
        var byProject = new Dictionary<ProjectId, List<string>>();

        foreach (var id in changed)
        {
            if (before.GetDocument(id) is not null || after.GetDocument(id) is not { FilePath: { } path })
                continue;

            if (!byProject.TryGetValue(id.ProjectId, out var files))
                byProject[id.ProjectId] = files = [];

            files.Add(path);
        }

        return byProject;
    }

    private static bool Moved(Solution before, Solution after, IReadOnlyList<DocumentId> changed)
    {
        foreach (var document in changed)
        {
            if (before.GetDocument(document) is null || after.GetDocument(document) is null)
                return true;
        }

        return false;
    }

    public void DropSnapshots(IReadOnlyList<string> paths)
    {
        if (paths.Count is 0)
            return;

        lock (historyGate)
            Discard(paths);
    }

    public void ForgetHistory(string cause)
    {
        lock (historyGate)
        {
            if (history.Count is 0)
                return;

            dropped = Describe(history.Count, cause);
            history.Clear();
        }
    }

    public void Dispose()
    {
        watcher.Dispose();

        if (Retire())
            Shutdown();
    }

    internal string? UndoNote()
    {
        lock (historyGate)
            return history.Count is 0 ? dropped : Describe(history.Count, "the workspace reloaded");
    }

    internal IReadOnlyList<HistoryEntry> CarriedHistory()
    {
        lock (historyGate)
            return [.. history];
    }

    private static IEnumerable<HistoryEntry> Carried(Solution solution, IReadOnlyList<HistoryEntry>? carried) =>
        carried is null ? [] : carried.Select(entry => Remapped(solution, entry)).OfType<HistoryEntry>();

    private static HistoryEntry? Remapped(Solution solution, HistoryEntry entry)
    {
        if (entry.Deleted is not null)
            return entry;

        var documents = new List<DocumentRevision>(entry.Documents.Count);

        foreach (var revision in entry.Documents)
        {
            if (solution.GetDocumentIdsWithFilePath(revision.FilePath) is not [var id, ..])
                return null;

            documents.Add(revision with { Id = id });
        }

        return entry with { Documents = documents };
    }

    internal void Release()
    {
        if (Returned())
            Shutdown();
    }

    private Solution Forked() => SeverityRemaps.Rebound(AnalyzerRebind.Rebound(workspace.CurrentSolution, ShadowCopyAnalyzerLoader.Shared), Load.Remapped);

    private bool Committed(Landing landing, HistoryEntry entry)
    {
        lock (historyGate)
        {
            if (writes.Overtaken(entry.Paths, Sync.SavedOutside).Length > 0 || !Applied(landing.Rebased, landing.Write))
                return false;

            Record(entry);

            Solution = WithAbsorbed(landing.Forked, entry.Paths);
            LastDiscard = CompilationDiscard.Edit;
            writes.Wrote(entry.Paths);

            return true;
        }
    }

    private async Task<Result<string>> RevertedAsync(HistoryEntry entry, CancellationToken cancellationToken)
    {
        Sync.Disturb();

        var origin = workspace.CurrentSolution;
        var target = origin;
        var restored = Solution;
        var readded = new List<DocumentRevision>();

        foreach (var revision in entry.Documents)
        {
            if (!target.ContainsDocument(revision.Id))
                readded.Add(revision);

            target = Restored(target, revision);
            restored = Restored(restored, revision);
        }

        var added = ByProject(readded);
        var snapshots = new List<ProjectSnapshot>();
        string? refused;

        try
        {
            await SnapshotsAsync(snapshots, target, added, cancellationToken).ConfigureAwait(false);
            using var write = await ReservedAsync(OwnOf(origin, target, snapshots, added.Count), cancellationToken).ConfigureAwait(false);

            refused = write is null
                ? "another program holds a file of the last change open, so nothing was reverted - close it there and call undo_last_change again"
                : Adopted(new(origin, restored, target, write), entry);
        }
        finally
        {
            await RestoredAsync(snapshots).ConfigureAwait(false);
        }

        return refused is null ? Result.Ok("reverted the last change" + TakeUnrestored()) : Result.Fail<string>(Errors.EditConflict(refused + TakeUnrestored()));
    }

    private string? Refused(Landing landing, HistoryEntry entry)
    {
        if (Array.Exists(entry.Paths, Sync.SavedOutside))
            return "a file of the last change was saved outside meanwhile, so nothing was reverted";

        return Applied(landing.Rebased, landing.Write) ? null : "the workspace refused the revert";
    }

    private string? Adopted(Landing landing, HistoryEntry entry)
    {
        lock (historyGate)
        {
            if (Refused(landing, entry) is { } refused)
                return refused;

            Solution = WithAbsorbed(landing.Forked, entry.Paths);
            writes.Wrote(entry.Paths);

            foreach (var path in entry.Paths)
                Sync.Settled(path, landing.Write.Files.StampOf(path));

            if (history.Count > 0 && ReferenceEquals(history[^1], entry))
                history.RemoveAt(history.Count - 1);

            return null;
        }
    }

    private static Dictionary<ProjectId, List<string>> ByProject(List<DocumentRevision> readded) => readded
        .GroupBy(revision => revision.Id.ProjectId)
        .ToDictionary(group => group.Key, group => group.Select(revision => revision.FilePath).ToList());

    private static Solution Restored(Solution solution, DocumentRevision revision) =>
        solution.ContainsDocument(revision.Id)
            ? solution.WithDocumentText(revision.Id, revision.Text)
            : solution.AddDocument(
                revision.Id,
                revision.Name,
                revision.Text,
                revision.Folders,
                revision.FilePath);

    private async Task<Solution> AbsorbedAsync(Solution solution, CancellationToken cancellationToken)
    {
        var target = workspace.CurrentSolution;

        foreach (var change in solution.GetChanges(Solution).GetProjectChanges())
            target = await ProjectedAsync(solution, target, change, cancellationToken).ConfigureAwait(false);

        return target;
    }

    private static async Task<Solution> ProjectedAsync(
        Solution source,
        Solution target,
        ProjectChanges change,
        CancellationToken cancellationToken)
    {
        var projected = target.RemoveDocuments([.. change.GetRemovedDocuments()]);

        foreach (var id in change.GetAddedDocuments())
            projected = await AddedAsync(source, projected, id, cancellationToken).ConfigureAwait(false);

        foreach (var id in change.GetChangedDocuments())
            projected = await ChangedAsync(source, projected, id, cancellationToken).ConfigureAwait(false);

        foreach (var id in change.GetChangedAdditionalDocuments())
            projected = await AdditionalAsync(source, projected, id, cancellationToken).ConfigureAwait(false);

        return projected;
    }

    private static async Task<Solution> AddedAsync(
        Solution source,
        Solution target,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if (source.GetDocument(id) is not { } document)
            return target;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return target.AddDocument(id, document.Name, text, document.Folders, document.FilePath);
    }

    private static async Task<Solution> ChangedAsync(
        Solution source,
        Solution target,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if (source.GetDocument(id) is not { } document || target.GetDocument(id) is null)
            return target;

        return target.WithDocumentText(id, await document.GetTextAsync(cancellationToken).ConfigureAwait(false));
    }

    private static async Task<Solution> AdditionalAsync(
        Solution source,
        Solution target,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if (source.GetAdditionalDocument(id) is not { } document || target.GetAdditionalDocument(id) is null)
            return target;

        return target.WithAdditionalDocumentText(id, await document.GetTextAsync(cancellationToken).ConfigureAwait(false));
    }

    private void Shutdown()
    {
        WorkspaceCensus.Retired(this);
        RazorGeneratedMap.Forget(Solution.ProjectIds);
        workspace.Dispose();
        Solution = workspace.CurrentSolution;
        Sync.Dispose();
        Indexes.Dispose();
    }
    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "The one-shot lazy bootstrap read the async gate names by name: the solution file is read once to learn the repository's dominant line ending.")]
    private static string DetectLineEnding(string solutionPath)
    {
        try
        {
            return LineEndings.Dominant(File.ReadAllText(solutionPath));
        }
        catch (IOException)
        {
            return Environment.NewLine;
        }
        catch (UnauthorizedAccessException)
        {
            return Environment.NewLine;
        }
    }

    private static async Task<HistoryEntry> CaptureAsync(
        Solution solution,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        var revisions = new List<DocumentRevision>(changed.Count);
        var paths = new List<string>(changed.Count);

        foreach (var id in changed)
        {
            if (solution.GetDocument(id) is not { FilePath: { } path } document)
                continue;

            revisions.Add(new DocumentRevision(
                id,
                await document.GetTextAsync(cancellationToken).ConfigureAwait(false),
                document.Name,
                [.. document.Folders],
                path));
            paths.Add(path);
        }

        return new HistoryEntry(revisions, [.. paths]);
    }

    private void Record(HistoryEntry entry)
    {
        if (entry.Documents.Count + entry.Created.Count is 0 && entry.Deleted is null)
            return;

        dropped = null;
        history.Add(entry);

        if (history.Count > HistoryDepth)
            history.RemoveAt(0);
    }

    private void Discard(IReadOnlyList<string> paths)
    {
        var index = history.FindIndex(entry => entry.Covers(paths));

        if (index < 0)
            return;

        dropped = Describe(history.Count - index, "an external change to " + PositionFormat.Relative(Root, paths[0]));
        history.RemoveRange(index, history.Count - index);
    }

    private static string Describe(int count, string cause) => string.Create(
        CultureInfo.InvariantCulture,
        $"{count} snapshot(s) were dropped after {cause}");

    private bool Retire()
    {
        lock (leaseGate)
        {
            if (retired)
                return false;

            retired = true;
            warmingCancellation.Cancel();
            warmingCancellation.Dispose();

            return leases is 0;
        }
    }

    private bool Returned()
    {
        lock (leaseGate)
        {
            leases--;

            return retired && leases is 0;
        }
    }

    internal readonly record struct DocumentRevision(
        DocumentId Id,
        SourceText Text,
        string Name,
        IReadOnlyList<string> Folders,
        string FilePath);

    internal sealed record HistoryEntry(IReadOnlyList<DocumentRevision> Documents, string[] Paths)
    {
        public IReadOnlyList<MarkupRevision> Markup { get; init; } = [];

        public IReadOnlyList<CreatedFile> Created { get; init; } = [];

        public DeletedFile? Deleted { get; init; }

        public bool Covers(IReadOnlyList<string> paths) =>
            Paths.Concat(Markup.Select(static revision => revision.Full)).Concat(Created.Select(static file => file.FullPath)).Any(path => paths.Contains(path, StringComparer.OrdinalIgnoreCase));
    }

    private string? SourceSample() => Solution
            .Projects
            .SelectMany(project => project.Documents)
            .Select(document => document.FilePath)
            .FirstOrDefault(file => file is { Length: > 0 } && SourceFile.IsCSharp(file) && !GeneratedCode.IsGenerated(Root, file));

    private static async Task<Solution> RebasedAsync(
        Solution origin,
        Solution solution,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        var target = origin;

        foreach (var id in changed)
            target = await ProjectedAsync(solution, target, id, cancellationToken).ConfigureAwait(false);

        return target;
    }

    private static Task<Solution> ProjectedAsync(
        Solution source,
        Solution target,
        DocumentId id,
        CancellationToken cancellationToken) =>
        target.GetDocument(id) is null
            ? AddedAsync(source, target, id, cancellationToken)
            : ChangedAsync(source, target, id, cancellationToken);

    public bool CompilationsDropped { get; private set; }

    public int Drops { get; private set; }

    public TimeSpan Idle => DateTimeOffset.UtcNow - LastUsedUtc;

    public bool DropCompilations(CompilationDiscard cause = CompilationDiscard.Idle)
    {
        lock (leaseGate)
        {
            if (leases is not 0 || retired)
                return false;

            StopWarming();
            warmPending = false;
            warmTargets = [];

            lock (historyGate)
            {
                Solution = Forked();
            }

            LastDiscard = cause;
            CompilationsDropped = true;
            DroppedAfter = Idle;
            Drops++;
            droppedNotice = true;
            Interlocked.Exchange(ref realizedNoticeTaken, 0);

            return true;
        }
    }

    public TimeSpan DroppedAfter { get; private set; }

    public bool CompilationsRealized
    {
        get
        {
            foreach (var project in Solution.Projects)
            {
                if (project.TryGetCompilation(out _))
                    return true;
            }

            return false;
        }
    }

    private int realizedNoticeTaken;

    public bool TakeRealizedNotice() =>
        Interlocked.CompareExchange(ref realizedNoticeTaken, 1, 0) is 0;

    private CancellationTokenSource warmingCancellation = new();
    private bool warmPending;

    internal Task Warming { get; private set; } = Task.CompletedTask;

    public void Warm(Func<bool> pressured)
    {
        lock (leaseGate)
        {
            if (!warmPending || Unwarmable(pressured))
                return;

            warmPending = false;
            var targets = warmTargets;
            warmTargets = [];
            var cancellationToken = warmingCancellation.Token;
            Warming = QuietlyAsync(Task.Run(() => RealizeAsync(targets, pressured, cancellationToken), CancellationToken.None));
        }
    }

    private async Task RealizeAsync(ProjectId[] targets, Func<bool> pressured, CancellationToken cancellationToken)
    {
        var order = targets.Length is 0 ? Solution.GetProjectDependencyGraph().GetTopologicallySortedProjects(cancellationToken) : targets;

        foreach (var id in order)
        {
            if (cancellationToken.IsCancellationRequested || pressured())
                return;

            await RealizeOneAsync(id, targets.Length > 0 && warmDiagnoses, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task QuietlyAsync(Task warming) =>
        await warming.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    private void StopWarming()
    {
        var stopped = warmingCancellation;
        warmingCancellation = new CancellationTokenSource();
        stopped.Cancel();
        stopped.Dispose();
    }

    public IReadOnlyList<string> EditedPaths
    {
        get
        {
            lock (historyGate)
            {
                var edited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in history)
                    edited.UnionWith(entry.Paths);

                return [.. edited.Order(StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    private bool Landed(Landing landing, HistoryEntry entry, IReadOnlyList<DocumentId> changed)
    {
        if (!Committed(landing, entry))
            return false;

        foreach (var path in entry.Paths)
            Sync.Settled(path, landing.Write.Files.StampOf(path));

        Sync.Bumped(ChangeKind.Code);

        if (Moved(landing.Before, Solution, changed))
            Sync.Bumped(ChangeKind.Files);

        return true;
    }

    private static string[] ProjectPaths(Solution solution, Dictionary<ProjectId, List<string>> added) =>
        [.. added.Keys.Select(id => solution.GetProject(id)?.FilePath).OfType<string>()];

    private async Task SnapshotsAsync(
        List<ProjectSnapshot> snapshots,
        Solution after,
        Dictionary<ProjectId, List<string>> added,
        CancellationToken cancellationToken)
    {
        foreach (var (projectId, files) in added)
        {
            if (await ProjectFileGuard.CaptureAsync(after.GetProject(projectId)?.FilePath, files, cancellationToken).ConfigureAwait(false) is { } snapshot)
                snapshots.Add(snapshot with { Synced = await AddedCoverage.IsCompleteAsync(after, projectId, files, cancellationToken).ConfigureAwait(false) && Sync.BeginRewrite(snapshot.ProjectPath) });
        }
    }

    private async Task RestoredAsync(List<ProjectSnapshot> snapshots)
    {
        foreach (var snapshot in snapshots)
            await SettledAsync(snapshot).ConfigureAwait(false);
    }

    private async Task SettledAsync(ProjectSnapshot snapshot)
    {
        try
        {
            if (await ProjectFileGuard.RestoreAsync(snapshot, CancellationToken.None).ConfigureAwait(false))
                return;
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Sync.Bumped(ChangeKind.Files);
        }
        finally
        {
            if (snapshot.Synced)
                Sync.EndRewrite(snapshot.ProjectPath, await ProjectFileGuard.RestoredStampAsync(snapshot, CancellationToken.None).ConfigureAwait(false));
        }

        unsettledProjects.Enqueue(snapshot);
    }

    public static int RealizedProjects(Solution solution)
    {
        var realized = 0;

        foreach (var project in solution.Projects)
        {
            if (!project.SupportsCompilation || project.TryGetCompilation(out _))
                realized++;
        }

        return realized;
    }

    public async Task<bool> AdoptAsync(Solution solution, CancellationToken cancellationToken)
    {
        Sync.Disturb();

        var rebased = await AbsorbedAsync(solution, cancellationToken).ConfigureAwait(false);

        lock (historyGate)
        {
            var previous = Solution;

            if (!Applied(rebased))
                return false;

            Solution = solution;
            writes.Wrote(ChangedPaths(previous, solution));

            return true;
        }
    }

    internal CompilationDiscard LastDiscard { get; private set; }

    private ProjectId[] warmTargets = [];
    private bool warmDiagnoses;

    internal void QueueWarm(ProjectId[] projects, bool diagnose = true)
    {
        lock (leaseGate)
        {
            if (projects.Length is 0 || Unqueueable)
                return;

            warmTargets = projects;
            warmDiagnoses = diagnose;
            warmPending = true;
        }
    }

    private bool Unwarmable(Func<bool> pressured) => retired || Busy(pressured);

    private async Task RealizeOneAsync(ProjectId id, bool diagnose, CancellationToken cancellationToken)
    {
        if (Solution.GetProject(id) is not { SupportsCompilation: true } project)
            return;

        var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);

        if (diagnose && compilation is not null)
            await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false);
    }

    private bool Busy(Func<bool> pressured) => !Warming.IsCompleted || pressured();

    private bool Unqueueable => retired || FullWarmPending;

    private bool FullWarmPending => warmPending && warmTargets.Length is 0;

    private readonly ConcurrentQueue<ProjectSnapshot> unsettledProjects = new();

    public string TakeUnrestored()
    {
        List<ProjectSnapshot> taken = [];

        while (unsettledProjects.TryDequeue(out var snapshot))
            taken.Add(snapshot);

        return taken is [] ? string.Empty : ProjectFileGuard.Unrestored(Root, taken);
    }
}
