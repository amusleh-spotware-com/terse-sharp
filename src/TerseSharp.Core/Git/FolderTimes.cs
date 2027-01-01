using System.Collections.Concurrent;

namespace TerseSharp.Core.Git;

internal static class FolderTimes
{
    private static readonly ConcurrentDictionary<string, bool> Known = new(StringComparer.OrdinalIgnoreCase);

    public static bool TellOfEntries(string path) =>
        !OperatingSystem.IsWindows() || (Path.GetPathRoot(path) is { Length: > 0 } drive && Known.GetOrAdd(drive, static root => TellOfEntriesOn(FormatOf(root))));

    public static bool TellOfEntriesOn(string? format) => format is "NTFS" or "ReFS";

    private static string? FormatOf(string drive)
    {
        try
        {
            return new DriveInfo(drive).DriveFormat;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
