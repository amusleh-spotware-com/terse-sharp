namespace TerseSharp.Core;

public static class FileRetirement
{
    public const int Attempts = 8;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    public static Task<string?> DeleteAsync(string path, CancellationToken cancellationToken) =>
        DeleteAsync(path, File.Delete, cancellationToken);

    public static async Task<string?> DeleteAsync(string path, Action<string> delete, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                delete(path);

                return null;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException && attempt == Attempts)
            {
                return failure.Message;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(Pause * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
