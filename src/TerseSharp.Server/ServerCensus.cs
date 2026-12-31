using System.Diagnostics;

namespace TerseSharp.Server;

internal sealed class ServerCensus(TimeProvider clock, Func<ServerProcess[]> servers, TimeSpan age)
{
    private Taken? taken;

    public ServerProcess[] Lingering()
    {
        var now = clock.GetUtcNow().UtcDateTime;

        if (Volatile.Read(ref taken) is not { } known || !known.Answers(now, age / 2))
            Volatile.Write(ref taken, known = new(now, servers()));

        return Array.FindAll(known.Servers, server => now - server.StartedUtc > age && IsRunning(server));
    }

    private static bool IsRunning(ServerProcess server)
    {
        if (!Process.TryGetProcessById(server.Pid, out var process))
            return false;

        using (process)
            return LingeringServers.Started(process) == server.StartedUtc;
    }

    private sealed record Taken(DateTime AtUtc, ServerProcess[] Servers)
    {
        public bool Answers(DateTime now, TimeSpan window) => now >= AtUtc && now - AtUtc < window;
    }
}
