using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private const int PartSize = 32;

    private readonly record struct SearchSource(ReadOnlyMemory<WorkspacePath> Paths, bool Proves, ContentWatch? Watch = null);

    private readonly record struct SearchPart(List<WorkspacePath> Files, FileHits[] Hits);

    private readonly record struct PendingScan(WorkspacePath File, FileHits[] Hits, int Index);

    private static async Task<Result<SearchPart>> EachAsync(SearchSource source, SearchPlan plan, CancellationToken cancellationToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = Channel.CreateUnbounded<PendingScan>();
        var sweeping = Task.Run(() => Swept(source, plan.Need, pending.Writer, stopping.Token), stopping.Token);

        try
        {
            await Parallel.ForEachAsync(
                pending.Reader.ReadAllAsync(cancellationToken),
                ParallelWork.Options(cancellationToken),
                async (scan, token) => scan.Hits[scan.Index] = await TimedAsync(scan.File, plan, token).ConfigureAwait(false))
                .ConfigureAwait(false);

            return Result.Ok(Joined(await sweeping.ConfigureAwait(false)));
        }
        catch (PatternTimeoutException stopped)
        {
            await stopping.CancelAsync().ConfigureAwait(false);
            await ((Task)sweeping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            return Result.Fail<SearchPart>(stopped.Error);
        }
    }

    private static SearchPart[] Swept(SearchSource source, SearchNeed need, ChannelWriter<PendingScan> pending, CancellationToken cancellationToken)
    {
        try
        {
            return PathSweep.Parts(
                PathSweep.Count(source.Paths.Length, PartSize),
                part => Queued(Unproven(PathSweep.Part(source.Paths, part, PartSize).Span, need, source), pending),
                cancellationToken);
        }
        finally
        {
            pending.Complete();
        }
    }

    private static List<WorkspacePath> Unproven(ReadOnlySpan<WorkspacePath> paths, SearchNeed need, SearchSource source)
    {
        List<WorkspacePath> unproven = [];

        foreach (ref readonly var path in paths)
        {
            if (!source.Proves || path.Slot?.ProvesAbsence(path.FullPath, need, source.Watch) is not true)
                unproven.Add(path);
        }

        return unproven;
    }

    private static SearchPart Queued(List<WorkspacePath> files, ChannelWriter<PendingScan> pending)
    {
        var hits = files is [] ? [] : new FileHits[files.Count];

        for (var index = 0; index < hits.Length; index++)
            pending.TryWrite(new(files[index], hits, index));

        return new(files, hits);
    }

    private static SearchPart Joined(SearchPart[] parts) => new(
        [.. parts.SelectMany(static part => part.Files)],
        [.. parts.SelectMany(static part => part.Hits)]);

    private static async Task<FileHits> TimedAsync(WorkspacePath file, SearchPlan plan, CancellationToken cancellationToken)
    {
        try
        {
            return await ScanAsync(file, plan, cancellationToken).ConfigureAwait(false);
        }
        catch (RegexMatchTimeoutException timeout)
        {
            throw new PatternTimeoutException(file.RelativePath, timeout);
        }
    }
}
