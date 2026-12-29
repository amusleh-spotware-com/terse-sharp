namespace TerseSharp.Core;

public static class PolicyFiles
{
    private const string Advice = " - read before the first edit and write code that fits; the last file wins per key";

    public static Task<string?> DescribeAsync(string root, CancellationToken cancellationToken) =>
        DescribeAsync(root, TerseConfigFile.Home(), cancellationToken);

    internal static async Task<string?> DescribeAsync(string root, string? home, CancellationToken cancellationToken)
    {
        var chain = await TerseConfigFile.PolicyChainAsync(root, home, cancellationToken).ConfigureAwait(false);
        var options = await PolicySettings.LoadAsync(chain, home, cancellationToken).ConfigureAwait(false);

        return options switch
        {
            { Failure: not null } => "WARNING " + PolicySettings.Notice(options),
            { Configured: true, Enabled: true } => "policy=" + string.Join(", ", chain.Select(path => PathBoundary.Contains(root, path) ? PositionFormat.Relative(root, path) : path)) + Advice + Unread(options),
            _ => null,
        };
    }

    private static string Unread(PolicyOptions options) => options.Ignored.IsEmpty ? string.Empty : "\nWARNING " + PolicyNotice.Catalogue(options);
}
