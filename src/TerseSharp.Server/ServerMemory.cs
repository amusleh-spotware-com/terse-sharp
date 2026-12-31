using System.Diagnostics;

namespace TerseSharp.Server;

internal readonly record struct MeasuredServer(LiveServer Server, long Bytes);

internal static class ServerMemory
{
    public static async Task<IReadOnlyList<MeasuredServer>> ReadAsync(string home, CancellationToken cancellationToken)
    {
        var roll = await ServerRecords.ReadAllAsync(home, cancellationToken).ConfigureAwait(false);

        return [.. roll.Live.Select(static server => new MeasuredServer(server, Resident(server.Pid))).Where(static measured => measured.Bytes > 0)];
    }

    private static long Resident(int pid)
    {
        if (!Process.TryGetProcessById(pid, out var process))
            return 0;

        using (process)
            return Doctor.Resident(process);
    }
}
