namespace TerseSharp.Core;

internal sealed record DeletedFile(string FullPath, byte[]? Bytes)
{
    public const int Limit = 1024 * 1024;

    public UnixFileMode? Mode { get; private init; }

    public static DeletedFile OfDirectory(string full) => new(full, null);

    public static async Task<DeletedFile?> ReadAsync(string full, CancellationToken cancellationToken) => new FileInfo(full).Length <= Limit
        ? new(full, await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false)) { Mode = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(full) }
        : null;

    public async Task<bool> IsTakenAsync(CancellationToken cancellationToken) => Bytes is { } bytes
        ? Directory.Exists(FullPath) || (File.Exists(FullPath) && !await HoldsAsync(bytes, cancellationToken).ConfigureAwait(false))
        : File.Exists(FullPath);

    public async Task PutBackAsync(CancellationToken cancellationToken)
    {
        if (Bytes is not { } bytes)
        {
            Directory.CreateDirectory(FullPath);

            return;
        }

        if (File.Exists(FullPath))
            return;

        if (Path.GetDirectoryName(FullPath) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);

        await WrittenAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    private async Task WrittenAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(FullPath, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous });

        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);

        if (Mode is { } mode && !OperatingSystem.IsWindows())
            File.SetUnixFileMode(FullPath, mode);
    }

    private async Task<bool> HoldsAsync(byte[] bytes, CancellationToken cancellationToken) =>
        (await File.ReadAllBytesAsync(FullPath, cancellationToken).ConfigureAwait(false)).AsSpan().SequenceEqual(bytes);
}
