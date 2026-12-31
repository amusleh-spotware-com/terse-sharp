using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct LookupAnswer(IReadOnlyCollection<ResxUsage> Usages, int Composed);

internal sealed class LookupSweep(string root, ResxLookup lookup)
{
    private const int PartSize = 256;

    private readonly ConcurrentBag<ResxUsage> usages = [];
    private int composed;

    public static async Task<LookupAnswer> OfAsync(WorkspaceIndexes indexes, string root, ResxLookup lookup, CancellationToken cancellationToken)
    {
        var listed = indexes.Paths().Listed;

        if (indexes.ProvesContent)
        {
            var proven = await new LookupSweep(root, lookup).OverAsync(new(listed, Proves: true, indexes.Watch()), cancellationToken).ConfigureAwait(false);

            if (indexes.ProvesContent)
                return proven;
        }

        return await new LookupSweep(root, lookup).OverAsync(new(listed, Proves: false, null), cancellationToken).ConfigureAwait(false);
    }

    public static Task<LookupAnswer> UnderAsync(string root, ResxLookup lookup, CancellationToken cancellationToken) =>
        new LookupSweep(root, lookup).OverAsync(new(PathIndex.Build(root).Listed, Proves: false, null), cancellationToken);

    private async Task<LookupAnswer> OverAsync(Ground ground, CancellationToken cancellationToken)
    {
        var parts = PathSweep.Parts(
            PathSweep.Count(ground.Paths.Length, PartSize),
            part => Unknown(PathSweep.Part(ground.Paths, part, PartSize).Span, ground),
            cancellationToken);

        await Parallel.ForEachAsync(parts.SelectMany(static part => part), ParallelWork.Options(cancellationToken), ReadAsync).ConfigureAwait(false);

        return new(usages, composed);
    }

    private List<WorkspacePath> Unknown(ReadOnlySpan<WorkspacePath> paths, Ground ground)
    {
        List<WorkspacePath> unknown = [];

        foreach (ref readonly var path in paths)
        {
            if (!ResxUsageService.IsScannable(path.FullPath.AsSpan()))
                continue;

            if (ground.Proves && Known(path, ground.Watch) is { } counted)
                Interlocked.Add(ref composed, counted);
            else
                unknown.Add(path);
        }

        return unknown;
    }

    private int? Known(in WorkspacePath path, ContentWatch? watch)
    {
        if (path.Slot is not { Current: { IsBlank: false } held } slot || lookup.Need.MayMatch(held))
            return null;

        return CountOf(held) is { } counted && slot.Proves(path.FullPath, held, watch) ? counted : null;
    }

    private static int? CountOf(ContentSketch held) =>
        held.Composed ?? (ComposedLookup.Need.MayMatch(held) ? null : 0);

    private async ValueTask ReadAsync(WorkspacePath path, CancellationToken cancellationToken)
    {
        try
        {
            var held = path.Slot?.Current;
            var ticket = SketchTicket.For(path);
            using var content = await PooledBytes.ReadAsync(path.FullPath, cancellationToken).ConfigureAwait(false);
            var counted = Read(path, content.Span);

            Interlocked.Add(ref composed, counted);
            Sketched(path, content.Span, ticket, held)?.Counted(counted);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private int Read(WorkspacePath path, ReadOnlySpan<byte> content)
    {
        var isWide = ByteOrderMark.Detect(content).CodeUnit > 1;
        var isNamed = isWide || lookup.MayBeIn(content);

        if (!isNamed && !ComposedLookup.MayBeIn(content))
            return 0;

        using var text = DecodedText.AsRead(content);

        foreach (var usage in isNamed ? lookup.In(text.Span, PositionFormat.Relative(root, path.FullPath)) : [])
            usages.Add(usage);

        return ComposedLookup.CountIn(text.Span);
    }

    private static ContentSketch? Sketched(WorkspacePath path, ReadOnlySpan<byte> content, SketchTicket ticket, ContentSketch? held)
    {
        if (ByteOrderMark.Detect(content).CodeUnit > 1)
            return null;

        return ticket.Drawn(content) ?? (held is { Composed: null } && FileProof.Of(path.FullPath) == held.Proof ? held : null);
    }

    private readonly record struct Ground(ReadOnlyMemory<WorkspacePath> Paths, bool Proves, ContentWatch? Watch);
}
