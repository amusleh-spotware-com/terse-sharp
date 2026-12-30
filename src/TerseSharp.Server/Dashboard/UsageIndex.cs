using System.Collections.Immutable;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal readonly record struct LineSpan(string Path, long Offset, int Length);

internal sealed record IndexedCall(long Id, CallEvent Call, LineSpan Line);

internal sealed record UsageSnapshot(long Version, ImmutableArray<IndexedCall> Calls, ImmutableArray<BlockEvent> Blocks)
{
    public static UsageSnapshot Empty { get; } = new(0, [], []);
}

internal sealed class UsageIndex(string home) : IDisposable
{
    private const int ReadAttempts = 10;

    private static readonly TimeSpan ReadPause = TimeSpan.FromMilliseconds(20);

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, FileEvents> files = [with(StringComparer.Ordinal)];

    private UsageSnapshot current = UsageSnapshot.Empty;
    private long lastId;
    private DateTime lastCleared = File.GetLastWriteTimeUtc(DashboardFolder.Cleared(home));

    public void Dispose() => gate.Dispose();

    public async Task<UsageSnapshot> RefreshedAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (await AbsorbedAsync(cancellationToken).ConfigureAwait(false))
                current = Combined(current.Version + 1);

            return current;
        }
        finally
        {
            gate.Release();
        }
    }

    public static async Task<CallEvent?> WholeAsync(LineSpan line, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < ReadAttempts && File.Exists(line.Path); attempt++)
        {
            if (await ReadAsync(line, cancellationToken).ConfigureAwait(false) is { } call)
                return call;

            await Task.Delay(ReadPause, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task<CallEvent?> ReadAsync(LineSpan line, CancellationToken cancellationToken)
    {
        var bytes = new byte[line.Length];

        try
        {
            var stream = Opened(line.Path);

            await using (stream.ConfigureAwait(false))
            {
                stream.Position = line.Offset;
                await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            }

            return Parsed(bytes) as CallEvent;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<bool> AbsorbedAsync(CancellationToken cancellationToken)
    {
        var cleared = File.GetLastWriteTimeUtc(DashboardFolder.Cleared(home));

        if (cleared != lastCleared)
            files.Clear();

        var present = EventStorage.Files(home);
        var changed = cleared != lastCleared | Forgotten(present);

        lastCleared = cleared;

        foreach (var file in present)
            changed |= await AbsorbedAsync(file, cancellationToken).ConfigureAwait(false);

        return changed;
    }

    private bool Forgotten(FileInfo[] present)
    {
        var lengths = present.ToDictionary(static file => file.FullName, static file => file.Length, StringComparer.Ordinal);
        string[] gone = [.. files.Where(known => !lengths.TryGetValue(known.Key, out var length) || length < known.Value.Read).Select(static known => known.Key)];

        foreach (var path in gone)
            files.Remove(path);

        return gone.Length > 0;
    }

    private async Task<bool> AbsorbedAsync(FileInfo file, CancellationToken cancellationToken)
    {
        var known = files.GetValueOrDefault(file.FullName, FileEvents.None);

        if (file.Length <= known.Read || await AppendedAsync(file.FullName, known.Read, cancellationToken).ConfigureAwait(false) is not { Length: > 0 } bytes)
            return false;

        files[file.FullName] = Extended(known, file.FullName, bytes);

        return true;
    }

    private static async Task<byte[]> AppendedAsync(string path, long from, CancellationToken cancellationToken)
    {
        try
        {
            var stream = Opened(path);

            await using (stream.ConfigureAwait(false))
            {
                var bytes = new byte[Math.Max(0, stream.Length - from)];

                stream.Position = from;
                await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);

                return bytes[..(bytes.AsSpan().LastIndexOf((byte)'\n') + 1)];
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private FileEvents Extended(FileEvents known, string path, byte[] bytes)
    {
        var calls = known.Calls.ToBuilder();
        var blocks = known.Blocks.ToBuilder();

        foreach (var range in bytes.AsSpan().Split((byte)'\n'))
        {
            var (offset, length) = range.GetOffsetAndLength(bytes.Length);

            switch (Parsed(bytes.AsSpan(offset, length)))
            {
                case CallEvent call:
                    calls.Add(new(++lastId, call with { Arguments = string.Empty, Answer = string.Empty }, new(path, known.Read + offset, length)));
                    break;
                case BlockEvent block:
                    blocks.Add(block);
                    break;
            }
        }

        return new(known.Read + bytes.Length, calls.ToImmutable(), blocks.ToImmutable());
    }

    private UsageSnapshot Combined(long version) => new(
        version,
        [.. files.Values.SelectMany(static file => file.Calls).OrderBy(static entry => entry.Call.At)],
        [.. files.Values.SelectMany(static file => file.Blocks).OrderBy(static block => block.At)]);

    private static FileStream Opened(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, FileOptions.Asynchronous);

    private static UsageEvent? Parsed(ReadOnlySpan<byte> line)
    {
        try
        {
            return line.IsEmpty ? null : JsonSerializer.Deserialize(line, UsageJson.Default.UsageEvent);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record FileEvents(long Read, ImmutableArray<IndexedCall> Calls, ImmutableArray<BlockEvent> Blocks)
    {
        public static FileEvents None { get; } = new(0, [], []);
    }
}
