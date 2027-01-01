using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class TreeWatch(JournalFeed feed, FolderWatch above, string root)
{
    private const int MostFolders = 20_000;
    private const string GitFolder = @"\.git";
    private const string Modules = @"\.git\modules";

    private readonly Dictionary<long, bool> within = [];
    private readonly HashSet<long> writing = [];

    private bool isLinked;

    public bool IsSettled => writing.Count is 0 && !isLinked;

    public static TreeWatch? Start(string root)
    {
        var above = new FolderWatch();

        return above.Covers(Path.Join(root, GitFolder))
            && WindowsFileStat.TryIdentifyFolder(root, out var identity)
            && JournalFeed.Start(root) is { } feed
            && feed.Locate(identity).Path is { } located
                ? new(feed, above, located.TrimEnd('\\'))
                : null;
    }

    public bool? IsTouched()
    {
        if (feed.Take() is not { } records)
            return null;

        var gone = Gone(records);
        var isTouched = false;

        foreach (var record in records)
        {
            if (above.IsMovedBy(record))
                return null;

            isTouched |= Reaches(record, gone);
        }

        return isTouched;
    }

    private static Dictionary<long, long> Gone(IReadOnlyList<JournalRecord> records)
    {
        Dictionary<long, long> gone = [];

        foreach (var record in records)
        {
            if (record.DeletesAFolder)
                gone[record.File] = record.Parent;
        }

        return gone;
    }

    private bool Reaches(JournalRecord record, Dictionary<long, long> gone)
    {
        if (record.RenamesAFolder || within.Count > MostFolders)
            within.Clear();

        if (record.IsClosed)
            writing.Remove(record.File);

        if (!IsWithin(record.Parent, gone))
            return false;

        isLinked |= record.LinksAFolder;

        if (!record.IsClosed)
            writing.Add(record.File);

        return true;
    }

    private bool IsWithin(long folder, Dictionary<long, long> gone)
    {
        if (within.TryGetValue(folder, out var known))
            return known;

        return within[folder] = feed.Locate(folder) switch
        {
            { Path: { } path } => Reads(root, path),
            { IsDenied: true } => false,
            _ => !gone.TryGetValue(folder, out var parent) || IsWithin(parent, gone),
        };
    }

    internal static bool Reads(string root, ReadOnlySpan<char> folder)
    {
        if (!folder.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return false;

        var below = folder[root.Length..];

        return below.IsEmpty || (below[0] is '\\' && (!IsAt(below, GitFolder) || IsAt(below, Modules)));
    }

    private static bool IsAt(ReadOnlySpan<char> below, ReadOnlySpan<char> folder) =>
        below.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (below.Length == folder.Length || below[folder.Length] is '\\');
}
