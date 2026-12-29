namespace TerseSharp.Core;

public static class HeldFiles
{
    public static Result<FileService.FileWrite[]> Corrected(string root, IReadOnlyList<FileService.FileWrite> held, IReadOnlyList<FileService.FileWrite> passed, int limit)
    {
        if (root.Length is 0)
        {
            return Refused(
                "the token was held before its workspace was resolved, so files= cannot be matched with the paths it holds",
                "replay the token with workspace= and dryRun=true first, then pass files= beside the token that preview prints");
        }

        if (Repeated(root, passed) is { } repeated)
            return Refused($"files= names {repeated} more than once", "send one entry per file, with the content it should hold");

        var merged = Merged(root, held, passed);

        return merged.Length > limit
            ? Refused(
                string.Create(CultureInfo.InvariantCulture, $"files= adds {merged.Length - held.Count} file(s) to the {held.Count} the token holds, at most {limit} are written in one call"),
                "replay the token with the corrected files alone, then send the added ones in their own call")
            : Result.Ok(merged);
    }

    private static string? Repeated(string root, IReadOnlyList<FileService.FileWrite> passed) => passed
        .GroupBy(file => Path.GetFullPath(file.Path, root), PathBoundary.Comparer)
        .FirstOrDefault(static group => group.Count() > 1)?
        .First().Path;

    private static FileService.FileWrite[] Merged(string root, IReadOnlyList<FileService.FileWrite> held, IReadOnlyList<FileService.FileWrite> passed)
    {
        List<FileService.FileWrite> merged = [with(held.Count + passed.Count), .. held];

        foreach (var file in passed)
        {
            var full = Path.GetFullPath(file.Path, root);
            var index = merged.FindLastIndex(kept => PathBoundary.Comparer.Equals(Path.GetFullPath(kept.Path, root), full));

            if (index < 0)
                merged.Add(file);
            else
                merged[index] = file with { Force = file.Force || merged[index].Force };
        }

        return [.. merged];
    }

    private static Result<FileService.FileWrite[]> Refused(string message, string remedy) =>
        Result.Fail<FileService.FileWrite[]>(Errors.Invalid(message, remedy));
}
