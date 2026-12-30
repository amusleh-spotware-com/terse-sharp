using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal sealed class SettingsWatch(string home)
{
    private readonly string path = DashboardFolder.Settings(home);

    private Reading last = new(default, DashboardSettings.Default);

    public async ValueTask<DashboardSettings> CurrentAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await FreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return DashboardSettings.Default;
        }
    }

    private async ValueTask<DashboardSettings> FreshAsync(CancellationToken cancellationToken)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        var known = Volatile.Read(ref last);

        if (known.Stamp == stamp)
            return known.Settings;

        var read = new Reading(stamp, await SettingsFile.ReadAsync(home, cancellationToken).ConfigureAwait(false));

        Volatile.Write(ref last, read);

        return read.Settings;
    }

    private sealed record Reading(DateTime Stamp, DashboardSettings Settings);
}
