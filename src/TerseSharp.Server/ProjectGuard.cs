namespace TerseSharp.Server;

internal static class ProjectGuard
{
    internal const string Project = "project";
    internal const string Managed = "managed";

    private const string Command = "terse guard";

    private static readonly string[] SettingsFiles = ["settings.json", "settings.local.json"];

    internal static async Task<AssetState> WithAsync(AssetState state, string? root, CancellationToken cancellationToken) =>
        !state.GuardInstalled && await SourceAsync(root, cancellationToken).ConfigureAwait(false) is { } source
            ? state with { GuardInstalled = true, GuardCurrent = true, GuardSource = source }
            : state;

    private static async Task<string?> SourceAsync(string? root, CancellationToken cancellationToken)
    {
        if (root is not null && await FindAsync(root, cancellationToken).ConfigureAwait(false) is not null)
            return Project;

        return await RunsGuardAsync(ManagedSettings(), cancellationToken).ConfigureAwait(false) ? Managed : null;
    }

    internal static async Task<string?> FindAsync(string root, CancellationToken cancellationToken)
    {
        var home = ClientRegistrar.Home();

        for (var directory = new DirectoryInfo(root); directory is not null && !directory.FullName.Equals(home, PathBoundary.Comparison); directory = directory.Parent)
        {
            foreach (var name in SettingsFiles)
            {
                var path = Path.Combine(directory.FullName, ".claude", name);

                if (await RunsGuardAsync(path, cancellationToken).ConfigureAwait(false))
                    return path;
            }

            if (Path.Exists(Path.Combine(directory.FullName, ".git")))
                return null;
        }

        return null;
    }

    private static async Task<bool> RunsGuardAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(path) && (await PointerFiles.ReadAsync(path, cancellationToken).ConfigureAwait(false)).Contains(Command, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ManagedSettings() => Path.Combine(ManagedFolder(), "managed-settings.json");

    private static string ManagedFolder() => 0 switch
    {
        _ when OperatingSystem.IsWindows() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ClaudeCode"),
        _ when OperatingSystem.IsMacOS() => "/Library/Application Support/ClaudeCode",
        _ => "/etc/claude-code",
    };
}
