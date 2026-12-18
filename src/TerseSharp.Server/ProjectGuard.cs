namespace TerseSharp.Server;

internal static class ProjectGuard
{
    private const string Command = "terse guard";

    private static readonly string[] SettingsFiles = ["settings.json", "settings.local.json"];

    internal static async Task<AssetState> WithAsync(AssetState state, string? root, CancellationToken cancellationToken) =>
        state.GuardInstalled || root is null || await FindAsync(root, cancellationToken).ConfigureAwait(false) is null
            ? state
            : state with { GuardInstalled = true, GuardCurrent = true };

    internal static async Task<string?> FindAsync(string root, CancellationToken cancellationToken)
    {
        foreach (var name in SettingsFiles)
        {
            var path = Path.Combine(root, ".claude", name);

            if (File.Exists(path) && (await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).Contains(Command, StringComparison.Ordinal))
                return path;
        }

        return null;
    }
}
