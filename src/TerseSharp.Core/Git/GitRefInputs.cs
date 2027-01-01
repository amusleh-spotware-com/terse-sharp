namespace TerseSharp.Core.Git;

public static class GitRefInputs
{
    private const int MostRefs = 2_000;
    private const int MostLinks = 5;
    private const string Pointer = "ref: ";

    private static readonly string[] Places = ["", "refs", "refs/tags", "refs/heads", "refs/remotes"];

    public static async Task<string[]?> OfAsync(GitPlace place, string? reference, CancellationToken cancellationToken)
    {
        if (GitReference.Names(reference) is not { } names)
            return null;

        HashSet<string> inputs = [with(PathBoundary.Comparer), .. Shared(place)];

        foreach (var name in names)
        {
            if (!GitReference.IsWholeId(name))
                inputs.UnionWith(await FollowedAsync(place, name, cancellationToken).ConfigureAwait(false));

            if (GitReference.AbbreviatedId(name) is { } bucket)
                inputs.Add(Path.Join(place.Objects, bucket));
        }

        return [.. inputs];
    }

    public static string[]? Every(GitPlace place)
    {
        List<string> inputs = [.. Shared(place)];

        foreach (var home in place.Homes)
        {
            var root = new DirectoryInfo(Path.Join(home, "refs"));

            inputs.Add(root.FullName);

            if (root.Exists)
                inputs.AddRange(root.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(static entry => entry.FullName).Take(MostRefs));
        }

        return inputs.Count > MostRefs ? null : [.. inputs];
    }

    private static string[] Shared(GitPlace place) =>
    [
        Path.Join(place.Own, "HEAD"),
        Path.Join(place.Common, "packed-refs"),
        Path.Join(place.Common, "refs", "replace"),
        Path.Join(place.Common, "shallow"),
        Path.Join(place.Common, "info", "grafts"),
        Path.Join(place.Objects, "info", "alternates"),
        Path.Join(place.Objects, "pack"),
    ];

    private static async Task<List<string>> FollowedAsync(GitPlace place, string name, CancellationToken cancellationToken)
    {
        List<string> followed = [.. Candidates(place, name)];

        var links = 0;

        for (var index = 0; index < followed.Count && links < MostLinks; index++)
        {
            if (await PointedAsync(followed[index], cancellationToken).ConfigureAwait(false) is not { } target)
                continue;

            links++;
            followed.AddRange(place.Homes.Select(home => Joined(home, target)).Where(file => !followed.Contains(file, PathBoundary.Comparer)));
        }

        return followed;
    }

    private static IEnumerable<string> Candidates(GitPlace place, string name)
    {
        foreach (var home in place.Homes)
        {
            foreach (var folder in Places)
                yield return Joined(home, Path.Join(folder, name));

            yield return Joined(home, Path.Join("refs/remotes", name, "HEAD"));
        }
    }

    private static string Joined(string home, string name) => Path.GetFullPath(Path.Join(home, name));

    private static async Task<string?> PointedAsync(string file, CancellationToken cancellationToken)
    {
        if (!File.Exists(file))
            return null;

        try
        {
            var text = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);

            return text.StartsWith(Pointer, StringComparison.Ordinal) ? text[Pointer.Length..].Trim() : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
