namespace TerseSharp.Core;

internal readonly record struct FileProof(long Written, long Changed, long Length, long Identity)
{
    private const int FirstStatBuild = 16299;

    private static readonly long Margin = TimeSpan.FromSeconds(2).Ticks;

    public static readonly FileProof Unproven = new(-1, -1, -1, -1);

    public bool IsProven => Length >= 0;

    public static FileProof Of(string fullPath) =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, FirstStatBuild) && WindowsFileStat.TryRead(fullPath, out var proof)
            ? proof
            : Portable(fullPath);

    public static FileProof Settled(string fullPath)
    {
        var now = TimeProvider.System.GetUtcNow();
        var proof = Of(fullPath);

        return proof.IsSettledBefore(now) ? proof : Unproven;
    }

    public bool IsSettledBefore(DateTimeOffset moment) => IsProven && Math.Max(Written, Changed) < moment.UtcTicks - Margin;

    internal static FileProof Portable(string fullPath)
    {
        try
        {
            var info = new FileInfo(fullPath);

            return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) is 0
                ? new(info.LastWriteTimeUtc.Ticks, info.CreationTimeUtc.Ticks, info.Length, 0)
                : Unproven;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Unproven;
        }
    }
}
