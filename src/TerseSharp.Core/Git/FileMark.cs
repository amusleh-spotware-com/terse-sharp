namespace TerseSharp.Core.Git;

public readonly record struct FileMark
{
    private static readonly long Margin = TimeSpan.FromSeconds(2).Ticks;

    private readonly string path;
    private readonly FileSight sight;

    private FileMark(string path, FileSight sight)
    {
        this.path = path;
        this.sight = sight;
    }

    public bool IsProven => sight.Kind is not FileSightKind.Unknown;

    public static FileMark Of(string path) => new(path, Seen(path));

    public bool Holds() => IsProven && Seen(path) == sight;

    public bool IsSettledBefore(DateTimeOffset moment) => Math.Max(sight.Proof.Written, sight.Proof.Changed) < moment.UtcTicks - Margin;

    private static FileSight Seen(string path) => FileSight.Of(path) switch
    {
        { Kind: FileSightKind.Folder } when !FolderTimes.TellOfEntries(path) => new(FileSightKind.Unknown, FileProof.Unproven),
        { Kind: FileSightKind.Folder } folder => folder with { Proof = FileProof.Unproven with { Written = folder.Proof.Written } },
        var seen => seen,
    };

    public bool IsAbsent => sight.Kind is FileSightKind.Missing;

    public bool IsAbsentSince(DateTimeOffset moment)
    {
        var folder = Path.GetDirectoryName(path);

        while (folder is { Length: > 0 } && !Directory.Exists(folder))
            folder = Path.GetDirectoryName(folder);

        return folder is not { Length: > 0 } || (Of(folder) is { IsProven: true } seen && seen.IsSettledBefore(moment));
    }
}
