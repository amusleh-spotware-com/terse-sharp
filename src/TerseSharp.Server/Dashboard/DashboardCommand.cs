using System.CommandLine;
using System.Diagnostics;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class DashboardCommand
{
    private const int MaxPort = 65535;
    private const string Enable = "terse dashboard enable";

    public static Command Create()
    {
        var port = new Option<int?>("--port") { Description = "Port to listen on, 1024-65535. Omit for the first free one from 24290." };
        var noBrowser = new Option<bool>("--no-browser") { Description = "Print the address without opening a browser." };
        var dashboard = new Command("dashboard", "Open the local dashboard: tokens in, out and saved, every call, sessions, repositories with their policies, and what terse prevented. Off until 'terse dashboard enable'. Listens on this machine only and sends nothing.") { port, noBrowser, Switch("enable", "Start recording tool calls for the dashboard, in every running server too. Stored under ~/.terse/dashboard, readable by you alone.", enabled: true), Switch("disable", "Stop recording. What was recorded stays until 'terse dashboard clear'.", enabled: false), ClearCommand() };

        port.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int?>() is < 1024 or > MaxPort)
                result.AddError("--port takes 1024 to 65535");
        });

        dashboard.SetAction((result, cancellationToken) => ServeAsync(ClientRegistrar.Home(), result.GetValue(port), !result.GetValue(noBrowser), cancellationToken));

        return dashboard;
    }

    private static Command Switch(string name, string description, bool enabled)
    {
        var command = new Command(name, description);

        command.SetAction(async (_, cancellationToken) => Console.WriteLine(await SwitchedAsync(ClientRegistrar.Home(), enabled, cancellationToken).ConfigureAwait(false)));

        return command;
    }

    private static Command ClearCommand()
    {
        var command = new Command("clear", "Delete everything the dashboard recorded. The settings stay.");

        command.SetAction(static async (_, cancellationToken) => Console.WriteLine(Told(await EventStorage.ClearedAsync(ClientRegistrar.Home(), key: null, cancellationToken).ConfigureAwait(false))));

        return command;
    }

    private static string Told(ClearResult result) => string.Create(
        CultureInfo.InvariantCulture,
        $"deleted {result.Deleted} file(s){(result.Kept > 0 ? $", {result.Kept} still in use - run it again" : string.Empty)}");

    private static async Task<string> SwitchedAsync(string home, bool enabled, CancellationToken cancellationToken)
    {
        var settings = await SettingsFile.ReadAsync(home, cancellationToken).ConfigureAwait(false);

        await SettingsFile.WriteAsync(home, settings with { Enabled = enabled }, cancellationToken).ConfigureAwait(false);

        return enabled
            ? string.Create(CultureInfo.InvariantCulture, $"recording is on - {settings.Days} days, {settings.Megabytes} MB at most, in {DashboardFolder.Root(home)}\nnext: terse dashboard")
            : "recording is off - what was recorded stays until 'terse dashboard clear'";
    }

    private static async Task<int> ServeAsync(string home, int? port, bool open, CancellationToken cancellationToken)
    {
        if (!File.Exists(DashboardFolder.Settings(home)))
            return Refused(Errors.Invalid("the dashboard is off", "run '" + Enable + "' first; it records tool calls on this machine only"));

        if (await AssetFiles.LoadAsync(AssetFiles.Folder, cancellationToken).ConfigureAwait(false) is not { } assets)
            return Refused(Errors.Invalid("the dashboard files are missing from " + AssetFiles.Folder, "reinstall with 'dotnet tool update -g TerseSharp'"));

        using var host = DashboardHost.Started(port, assets, home, TimeProvider.System);

        if (host is null)
            return Refused(Errors.Invalid("the port is in use", "pass another --port, or none to take the first free one"));

        Console.WriteLine("dashboard  " + host.Address + "\nthe address holds this run's key - keep it to yourself; Ctrl+C stops it");

        if (open)
            Open(host.Address);

        await OwnerWatch.RunAsync(host, cancellationToken).ConfigureAwait(false);

        return 0;
    }

    private static int Refused(TerseError error)
    {
        Console.WriteLine(error.Render());

        return 1;
    }

    private static void Open(string address)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Console.WriteLine("no browser could be opened - open the address yourself");
        }
    }
}
