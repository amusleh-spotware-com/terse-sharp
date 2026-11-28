using System.Buffers;
using System.Collections.Immutable;

namespace TerseSharp.Core;

public static class AbsoluteSearchScope
{
    private static readonly SearchValues<char> GlobMarkers = SearchValues.Create("*?{[");

    public static ImmutableArray<string> Entries(TextSearchRequest request) =>
        request.Globs.IsDefaultOrEmpty ? [request.Glob] : request.Globs;

    public static string? Foreign(TextSearchRequest request, Func<string, bool> outside)
    {
        foreach (var entry in Entries(request))
        {
            if (Path.IsPathFullyQualified(entry) && outside(entry))
                return entry;
        }

        return null;
    }

    public static async Task<string> SearchAsync(TextSearchRequest request, string entry, CancellationToken cancellationToken)
    {
        var rerooted = Rerooted(request, entry);

        return rerooted.IsOk
            ? await TextSearchService.SearchOutsideAsync(rerooted.Value, cancellationToken).ConfigureAwait(false)
            : rerooted.Error!.Render();
    }

    public static Result<TextSearchRequest> Rerooted(TextSearchRequest request, string entry) =>
        Entries(request).Length > 1
            ? Result.Fail<TextSearchRequest>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{entry}' lies outside every loaded workspace, and one search answers about one root"),
                "pass it alone as path=, or pass root=<its directory> with the other globs relative to it"))
            : Split(request, Path.GetFullPath(entry), entry);

    public static TextSearchRequest Rebased(TextSearchRequest request, string root) => request with
    {
        Glob = Relative(request.Glob, root),
        Globs = request.Globs.IsDefaultOrEmpty ? request.Globs : ImmutableArray.CreateRange(request.Globs, Relative, root),
    };

    public static string Relative(string glob, string root)
    {
        if (!Path.IsPathFullyQualified(glob))
            return glob;

        var full = Path.GetFullPath(glob);

        return PathBoundary.Contains(root, full)
            ? Path.GetRelativePath(root, full) switch
            {
                "." => "**",
                var relative => relative.Replace(Path.DirectorySeparatorChar, '/'),
            }
            : glob;
    }

    public static WorkspacePath? Named(string root, string glob)
    {
        if (glob.Length == 0 || glob.AsSpan().IndexOfAny(GlobMarkers) >= 0)
            return null;

        var full = Path.GetFullPath(Path.Join(root, glob));

        return File.Exists(full) && PathBoundary.Contains(root, full)
            ? new WorkspacePath(full, Path.GetRelativePath(root, full))
            : null;
    }

    private static Result<TextSearchRequest> Split(TextSearchRequest request, string full, string entry)
    {
        if (File.Exists(full))
            return Result.Ok(request with { Root = Path.GetDirectoryName(full), Glob = Path.GetFileName(full), Globs = default });

        if (Directory.Exists(full))
            return Result.Ok(request with { Root = full, Glob = "**", Globs = default });

        var marker = full.AsSpan().IndexOfAny(GlobMarkers);

        return marker < 0
            ? Result.Fail<TextSearchRequest>(Absent(entry))
            : Result.Ok(Globbed(request, full, marker));
    }

    private static TextSearchRequest Globbed(TextSearchRequest request, string full, int marker)
    {
        var separator = full.AsSpan(0, marker).LastIndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = Math.Max(separator, Path.GetPathRoot(full.AsSpan()).Length);

        return request with { Root = full[..root], Glob = full[(separator + 1)..].Replace(Path.DirectorySeparatorChar, '/'), Globs = default };
    }

    private static TerseError Absent(string entry) => new(
        TerseErrorCode.DocumentNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{entry}' is not on disk, so there is no file to search"),
        "check the path, or list its directory with find_files root=<directory>");
}
