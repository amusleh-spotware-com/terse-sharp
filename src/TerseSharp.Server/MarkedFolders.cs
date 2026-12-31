using System.Collections.Concurrent;
using System.IO.Enumeration;

namespace TerseSharp.Server;

internal static class MarkedFolders
{
    private const int MaxFolders = 512;

    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(2);
    private static readonly string[] Endings = [".sln", ".slnx", ".slnf", ".csproj", ".fsproj", ".vbproj"];
    private static readonly EnumerationOptions Files = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
    private static readonly ConcurrentDictionary<string, Held> Known = new(StringComparer.Ordinal);

    public static string? Find(DirectoryInfo directory)
    {
        var path = directory.FullName;
        var written = Directory.GetLastWriteTimeUtc(path);

        if (Known.TryGetValue(path, out var held) && held.WrittenUtc == written)
            return held.Marker;

        if (!Directory.Exists(path))
            return null;

        var marker = First(path);

        if (Known.Count >= MaxFolders)
            Known.Clear();

        if (written < TimeProvider.System.GetUtcNow().UtcDateTime - Margin && Directory.GetLastWriteTimeUtc(path) == written)
            Known[path] = new(written, marker);

        return marker;
    }

    private static string? First(string folder)
    {
        var found = new string?[Endings.Length];
        var entries = new FileSystemEnumerable<Marked>(folder, static (ref entry) => new(RankOf(entry.FileName), entry.ToFullPath()), Files)
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory && RankOf(entry.FileName) >= 0,
        };

        foreach (var (rank, path) in entries)
            found[rank] ??= path;

        return Array.Find(found, static path => path is not null);
    }

    private static int RankOf(ReadOnlySpan<char> name)
    {
        for (var rank = 0; rank < Endings.Length; rank++)
        {
            if (name.EndsWith(Endings[rank], PathBoundary.Comparison))
                return rank;
        }

        return -1;
    }

    private readonly record struct Marked(int Rank, string Path);

    private readonly record struct Held(DateTime WrittenUtc, string? Marker);
}
