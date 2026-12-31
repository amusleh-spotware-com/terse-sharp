namespace TerseSharp.Core;

public static class PolicyFiles
{
    private const string Advice = " - read before the first edit and write code that fits; the last file wins per key";

    public static async Task<string?> DescribeAsync(string root, CancellationToken cancellationToken)
    {
        var chain = await TerseConfigFile.PolicyChainAsync(root, cancellationToken).ConfigureAwait(false);

        return Described(root, chain, await PolicyCache.ForAsync(root, chain, cancellationToken).ConfigureAwait(false));
    }

    internal static async Task<string?> DescribeAsync(string root, string? home, CancellationToken cancellationToken)
    {
        var chain = await TerseConfigFile.PolicyChainAsync(root, home, cancellationToken).ConfigureAwait(false);

        return Described(root, chain, await PolicySettings.LoadAsync(chain, home, cancellationToken).ConfigureAwait(false));
    }

    private static string? Described(string root, IReadOnlyList<string> chain, PolicyOptions options) => options switch
    {
        { Failure: not null } => "WARNING " + PolicySettings.Notice(options),
        { Configured: true, Enabled: true } => "policy=" + string.Join(", ", chain.Select(path => PathBoundary.Contains(root, path) ? PositionFormat.Relative(root, path) : path)) + Advice + Unread(options),
        _ => null,
    };

    private static string Unread(PolicyOptions options) => options.Ignored.IsEmpty ? string.Empty : "\nWARNING " + PolicyNotice.Catalogue(options);
}
