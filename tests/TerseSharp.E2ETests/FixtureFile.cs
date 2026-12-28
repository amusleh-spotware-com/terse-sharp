namespace TerseSharp.E2ETests;

internal static class FixtureFile
{
    private const int Attempts = 40;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    public static Task RestoreAsync(string path, string content, DateTime? stamp = null) =>
        RestoredAsync(path, stamp, () => File.WriteAllTextAsync(path, content, CancellationToken.None));

    public static Task RestoreAsync(string path, byte[] content, DateTime? stamp = null) =>
        RestoredAsync(path, stamp, () => File.WriteAllBytesAsync(path, content, CancellationToken.None));

    private static async Task RestoredAsync(string path, DateTime? stamp, Func<Task> write)
    {
        for (var attempt = 1; !await LandedAsync(path, stamp, write, attempt is Attempts); attempt++)
            await Task.Delay(Pause, CancellationToken.None);
    }

    private static async Task<bool> LandedAsync(string path, DateTime? stamp, Func<Task> write, bool last)
    {
        try
        {
            await write();

            if (stamp is { } written)
                File.SetLastWriteTimeUtc(path, written);

            return true;
        }
        catch (Exception held) when (!last && held is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
