using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class StampWatch(JournalFeed feed)
{
    private readonly FolderWatch folders = new();
    private readonly Dictionary<long, string> paths = [];
    private readonly HashSet<long> written = [];

    public static StampWatch? Start(string root) => JournalFeed.Start(root) is { } feed ? new(feed) : null;

    public IReadOnlyCollection<string>? Touched()
    {
        if (feed.Take() is not { } records)
            return null;

        if (records is [])
            return [];

        HashSet<string> touched = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var record in records)
        {
            if (folders.IsMovedBy(record))
                return null;

            Track(record);

            if (paths.TryGetValue(record.File, out var path))
                touched.Add(path);
        }

        return touched;
    }

    public bool TryHold(string path, FileProof proof)
    {
        if (proof.Identity is 0 || written.Contains(proof.Identity) || !folders.Covers(path))
            return false;

        return paths.TryAdd(proof.Identity, path) || paths[proof.Identity].Equals(path, StringComparison.OrdinalIgnoreCase);
    }

    private void Track(JournalRecord record)
    {
        if (record.IsClosed)
            written.Remove(record.File);
        else
            written.Add(record.File);
    }
}
