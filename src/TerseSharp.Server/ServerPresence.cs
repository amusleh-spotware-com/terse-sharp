using System.Diagnostics;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal enum ServerReach
{
    Unknown,
    Connected,
    Elsewhere,
    Absent,
}

internal static class ServerPresence
{
    private const string HomeVariable = "TERSE_HOME";

    private static readonly TimeSpan HookLifetime = TimeSpan.FromMinutes(1);

    private static int announced;

    public static McpRequestHandler<TRequest, TResult> Announcing<TRequest, TResult>(McpRequestHandler<TRequest, TResult> next) => async (request, cancellationToken) =>
    {
        if (Interlocked.Exchange(ref announced, 1) is 0 && !await AnnounceAsync(ClientRegistrar.Home(), await ServerRecords.StampedAsync(Current(), CancellationToken.None).ConfigureAwait(false), Peers(), CancellationToken.None).ConfigureAwait(false))
            Volatile.Write(ref announced, 0);

        return await next(request, cancellationToken).ConfigureAwait(false);
    };

    public static async Task<bool> AnnounceAsync(string home, LiveServer server, IReadOnlyList<ServerProcess> peers, CancellationToken cancellationToken)
    {
        if (!await ServerRecords.WriteAsync(home, server, cancellationToken).ConfigureAwait(false))
            return false;

        foreach (var peer in peers)
        {
            if (!File.Exists(ServerRecords.PathOf(home, peer.Pid)))
                await ServerRecords.WriteAsync(home, await ServerRecords.StampedAsync(new(peer.Pid, peer.StartedUtc, string.Empty, string.Empty), cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }

        await ServerRecords.PruneAsync(home, cancellationToken).ConfigureAwait(false);

        return true;
    }

    public static void Retire(string home) => ServerRecords.Delete(ServerRecords.PathOf(home, Environment.ProcessId));

    public static async Task<ServerReach> ReachAsync(string home, IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(ServerRecords.Folder(home)))
            return ServerReach.Unknown;

        var roll = await ServerRecords.ReadAllAsync(home, cancellationToken).ConfigureAwait(false);

        return roll switch
        {
            { Live: [], Unread: true } => ServerReach.Unknown,
            { Live: [] } => ServerReach.Absent,
            _ when roll.Live.Exists(server => directories.Any(directory => Related(server.Directory, directory))) => ServerReach.Connected,
            _ => ServerReach.Elsewhere,
        };
    }

    internal static LiveServer Current()
    {
        using var process = Process.GetCurrentProcess();

        return new(Environment.ProcessId, process.StartTime.ToUniversalTime(), Directory.GetCurrentDirectory(), UpdateSettings.Version());
    }

    private static ServerProcess[] Peers() => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 }
        ? []
        : [.. LingeringServers.Others().Where(static peer => DateTime.UtcNow - peer.StartedUtc > HookLifetime)];

    private static bool Related(string served, string directory) =>
        served.Length > 0 && (PathBoundary.Contains(served, directory) || PathBoundary.Contains(directory, served));
}
