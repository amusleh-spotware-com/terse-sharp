namespace TerseSharp.Core;

internal readonly record struct PathFilter(FileGlob[] Globs)
{
    public FileGlob? Exclude { get; init; }

    public string? Name { get; init; }

    public IReadOnlySet<string>? Tracked { get; init; }

    public HalfScope? Half { get; init; }

    public bool TextOnly { get; init; }

    public static PathFilter For(string root, ReadOnlySpan<string> globs, string? exclude)
    {
        var compiled = new FileGlob[globs.Length];

        for (var index = 0; index < globs.Length; index++)
            compiled[index] = FileGlob.Compile(TextSearchService.DirectoryGlob(root, globs[index]));

        return new(compiled) { Exclude = exclude is { Length: > 0 } dropped ? FileGlob.Compile(dropped) : null };
    }

    public bool Keeps(in WorkspacePath path) =>
        IsNamed(path.RelativePath) && IsSelected(path.RelativePath) && IsWanted(path);

    private bool IsNamed(ReadOnlySpan<char> relativePath) =>
        Name is not { Length: > 0 } name || Path.GetFileName(relativePath).Contains(name, StringComparison.OrdinalIgnoreCase);

    private bool IsSelected(ReadOnlySpan<char> relativePath)
    {
        foreach (var glob in Globs)
        {
            if (glob.MatchesRelative(relativePath))
                return true;
        }

        return false;
    }

    private bool IsWanted(in WorkspacePath path)
    {
        if (TextOnly && !TextSearchService.IsSearchableFile(path))
            return false;

        if (Exclude?.MatchesRelative(path.RelativePath) is true || Tracked?.Contains(path.RelativePath) is false)
            return false;

        return Half?.Keeps(path.FullPath) is not false;
    }
}
