namespace TerseSharp.Core;

internal enum FileSightKind
{
    Unknown,
    Missing,
    File,
    Folder,
}

internal readonly record struct FileSight(FileSightKind Kind, FileProof Proof)
{
    public static FileSight Of(string fullPath) => JournalSupport.IsAvailable && WindowsFileStat.See(fullPath) is { Kind: not FileSightKind.Unknown } seen
        ? seen
        : Portable(fullPath);

    private static FileSight Portable(string fullPath)
    {
        if (FileProof.Portable(fullPath) is { IsProven: true } proof)
            return new(FileSightKind.File, proof);

        if (Directory.Exists(fullPath))
            return new(FileSightKind.Folder, FileProof.Unproven with { Written = Directory.GetLastWriteTimeUtc(fullPath).Ticks });

        return new(Path.Exists(fullPath) ? FileSightKind.Unknown : FileSightKind.Missing, FileProof.Unproven);
    }
}
