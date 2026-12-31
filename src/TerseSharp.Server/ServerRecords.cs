using System.Diagnostics;
using System.Text.Json;

namespace TerseSharp.Server;

internal sealed record LoadedRoot(string Root, int Files);

internal sealed record LiveServer(int Pid, DateTime StartedUtc, string Directory, string Version, long? StartTicks = null)
{
    public IReadOnlyList<LoadedRoot>? Loaded { get; init; }
}

internal readonly record struct ServerRoll(List<LiveServer> Live, bool Unread);

internal static class ServerRecords
{
    private const string FolderName = "live";

    private static readonly TimeSpan ReusedPid = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Unreadable = TimeSpan.FromDays(1);

    public static string Folder(string home) => Path.Join(home, ".terse", FolderName);

    public static string PathOf(string home, int pid) => Path.Join(Folder(home), pid.ToString(CultureInfo.InvariantCulture) + ".json");

    public static async Task<LiveServer> StampedAsync(LiveServer server, CancellationToken cancellationToken) =>
        server with { StartTicks = await ProcessTicks.StartedAsync(server.Pid, cancellationToken).ConfigureAwait(false) };

    public static async Task<bool> WriteAsync(string home, LiveServer server, CancellationToken cancellationToken)
    {
        try
        {
            await AtomicWrite.TextAsync(PathOf(home, server.Pid), JsonSerializer.Serialize(server), workspaceDocument: false, cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task<ServerRoll> ReadAllAsync(string home, CancellationToken cancellationToken)
    {
        List<LiveServer> live = [];
        var unread = false;

        foreach (var path in Directory.Exists(Folder(home)) ? Directory.EnumerateFiles(Folder(home), "*.json") : [])
        {
            var server = await ReadAsync(path, cancellationToken).ConfigureAwait(false);

            unread |= server is null;

            if (server is not null && await AliveAsync(server, cancellationToken).ConfigureAwait(false))
                live.Add(server);
        }

        return new(live, unread);
    }

    public static async Task PruneAsync(string home, CancellationToken cancellationToken)
    {
        foreach (var path in Directory.EnumerateFiles(Folder(home), "*.json"))
        {
            var gone = await ReadAsync(path, cancellationToken).ConfigureAwait(false) is { } server
                ? !await AliveAsync(server, cancellationToken).ConfigureAwait(false)
                : DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > Unreadable;

            if (gone)
                Delete(path);
        }
    }

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }
    }

    internal static bool SameProcess(LiveServer recorded, long? ticks, DateTime? started) => (recorded.StartTicks, ticks) switch
    {
        ({ } then, { } now) => then == now,
        _ => started is null || started <= recorded.StartedUtc + ReusedPid,
    };

    private static async Task<LiveServer?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return JsonSerializer.Deserialize<LiveServer>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task<bool> AliveAsync(LiveServer server, CancellationToken cancellationToken)
    {
        if (!Process.TryGetProcessById(server.Pid, out var process))
            return false;

        using (process)
            return SameProcess(server, await ProcessTicks.StartedAsync(server.Pid, cancellationToken).ConfigureAwait(false), LingeringServers.Started(process));
    }
}
