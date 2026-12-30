using System.Text.Json;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class SettingsFile
{
    public static async Task<DashboardSettings> ReadAsync(string home, CancellationToken cancellationToken)
    {
        var path = DashboardFolder.Settings(home);

        try
        {
            return File.Exists(path) ? Parsed(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)) : DashboardSettings.Default;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return DashboardSettings.Default;
        }
    }

    public static async Task WriteAsync(string home, DashboardSettings settings, CancellationToken cancellationToken)
    {
        DashboardFolder.Created(DashboardFolder.Root(home));

        await AtomicWrite.TextAsync(DashboardFolder.Settings(home), JsonSerializer.Serialize(settings, DashboardJson.Default.DashboardSettings), workspaceDocument: false, cancellationToken).ConfigureAwait(false);
    }

    private static DashboardSettings Parsed(string text) =>
        JsonSerializer.Deserialize(text, DashboardJson.Default.DashboardSettings) is { } settings && settings.Fault() is null
            ? settings
            : DashboardSettings.Default;
}
