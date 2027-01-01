using System.Collections.Concurrent;
using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class FolderWatch
{
    private const long Unwatchable = 0;
    private const long Drive = -1;
    private const long DriveIdentity = 0x0005_0000_0000_0005;

    private readonly ConcurrentDictionary<string, long> identities = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<long, byte> watched = new();

    public bool Covers(string path) => Path.GetDirectoryName(path) is { } folder && IsWatched(folder);

    public bool IsMovedBy(JournalRecord record) => record.MovesAFolder && watched.ContainsKey(record.File);

    public void Forget(string path)
    {
        for (var folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
            identities.TryRemove(folder, out _);
    }

    private static bool IsDrive(string folder) => WindowsFileStat.TryIdentifyFolder(folder, out var identity) && identity is DriveIdentity;

    private bool IsWatched(string folder) => identities.GetOrAdd(folder, Identified) is not Unwatchable;

    private long Identified(string folder)
    {
        if (Path.GetDirectoryName(folder) is not { } parent)
            return IsDrive(folder) ? Drive : Unwatchable;

        if (!IsWatched(parent) || !WindowsFileStat.TryIdentifyFolder(folder, out var identity))
            return Unwatchable;

        watched[identity] = 0;

        return identity;
    }
}
