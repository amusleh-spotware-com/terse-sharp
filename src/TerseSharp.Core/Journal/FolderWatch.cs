using System.Collections.Concurrent;
using System.Runtime.Versioning;

namespace TerseSharp.Core;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class FolderWatch
{
    private const long Unwatchable = 0;
    private const long Drive = -1;

    private readonly ConcurrentDictionary<string, long> identities = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<long, byte> watched = new();

    public bool Covers(string path) => Path.GetDirectoryName(path) is { } folder && IsWatched(folder);

    public bool IsMovedBy(JournalRecord record) => record.MovesAFolder && watched.ContainsKey(record.File);

    private bool IsWatched(string folder) => identities.GetOrAdd(folder, Identified) is not Unwatchable;

    private long Identified(string folder)
    {
        if (Path.GetDirectoryName(folder) is not { } parent)
            return Drive;

        if (!IsWatched(parent) || !WindowsFileStat.TryIdentifyFolder(folder, out var identity))
            return Unwatchable;

        watched[identity] = 0;

        return identity;
    }
}
