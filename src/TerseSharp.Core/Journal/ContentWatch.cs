using System.Collections.Concurrent;
using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class ContentWatch(JournalFeed feed)
{
    private readonly FolderWatch folders = new();
    private readonly ConcurrentDictionary<long, ContentSlot> slots = new();
    private readonly ConcurrentDictionary<long, byte> written = new();
    private long turn;

    public long Turn => Volatile.Read(ref turn);

    public static ContentWatch? Start(string root) => JournalFeed.Start(root) is { } feed ? new(feed) : null;

    public bool IsCurrent()
    {
        Interlocked.Increment(ref turn);

        try
        {
            return feed.Take() is { } records && AreFollowed(records);
        }
        finally
        {
            Interlocked.Increment(ref turn);
        }
    }

    public bool TryHold(string path, FileProof proof, ContentSlot slot, long since)
    {
        if (long.IsOddInteger(since) || proof.Identity is 0 || written.ContainsKey(proof.Identity) || WorkspaceSync.Classify(path) is null || !folders.Covers(path))
            return false;

        var isHeld = ReferenceEquals(slots.GetOrAdd(proof.Identity, slot), slot);

        if (Turn == since)
            return isHeld;

        folders.Forget(path);

        return false;
    }

    private bool AreFollowed(IReadOnlyList<JournalRecord> records)
    {
        foreach (var record in records)
        {
            if (folders.IsMovedBy(record))
                return false;

            Track(record);

            if (slots.TryGetValue(record.File, out var slot))
                slot.Forget();
        }

        return true;
    }

    private void Track(JournalRecord record)
    {
        if (record.IsClosed)
            written.TryRemove(record.File, out _);
        else
            written[record.File] = 0;
    }
}
