using System.Diagnostics;
using System.Text.Json;

namespace TerseSharp.Server;

internal sealed record LiveServer(int Pid, DateTime StartedUtc, string Directory, string Version);

internal readonly record struct ServerRoll(List<LiveServer> Live, bool Unread);

internal static class ServerRecords
{
    private const string FolderName = "live";

    private static readonly TimeSpan ReusedPid = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Unreadable = TimeSpan.FromDays(1);

    public static string Folder(string home) => Path.Join(home, ".terse", FolderName);

    public static string PathOf(string home, int pid) => Path.Join(Folder(home), pid.ToString(CultureInfo.InvariantCulture) + ".json");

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

            if (server is not null && Alive(server))
                live.Add(server);
        }

        return new(live, unread);
    }

    public static async Task PruneAsync(string home, CancellationToken cancellationToken)
    {
        foreach (var path in Directory.EnumerateFiles(Folder(home), "*.json"))
        {
            if (await ReadAsync(path, cancellationToken).ConfigureAwait(false) is { } server ? !Alive(server) : DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > Unreadable)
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

    private static bool Alive(LiveServer server)
    {
        if (!Process.TryGetProcessById(server.Pid, out var process))
            return false;

        using (process)
            return LingeringServers.Started(process) is not { } started || started <= server.StartedUtc + ReusedPid;
    }
}
