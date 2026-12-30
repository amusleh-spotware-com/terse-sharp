using System.Collections.Immutable;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class RepositoryReports
{
    public static async Task<RepositoryDetail?> DetailAsync(UsageSnapshot all, UsageQuery query, CancellationToken cancellationToken)
    {
        var current = query.Current(all);

        if (Described(query.Repository, all, current, query) is not { } repository)
            return null;

        var chain = repository.Exists ? await TerseConfigFile.PolicyChainAsync(repository.Path, cancellationToken).ConfigureAwait(false) : [];
        var options = await PolicySettings.LoadAsync(chain, cancellationToken).ConfigureAwait(false);
        FindingRow[] findings = [.. current.Calls.SelectMany(entry => ReportParts.Findings(entry, query))];

        return new(
            repository,
            new(options.Configured, options.Effective.Active, options.AllowOverride, options.Failure, options.Ignored),
            await FilesAsync(chain, repository.Path, cancellationToken).ConfigureAwait(false),
            [.. PolicyRulesInUse.Effective(options.Effective, findings)]);
    }

    private static RepositoryRow? Described(string? key, UsageSnapshot all, UsageSnapshot current, UsageQuery query)
    {
        var known = ReportParts.Repositories(all, query).FirstOrDefault(row => string.Equals(row.Key, key, StringComparison.Ordinal));

        return known is null ? null : known with { Totals = UsageFigures.Totals(current.Calls, current.Blocks) };
    }

    private static async Task<ImmutableArray<ConfigFile>> FilesAsync(IReadOnlyList<string> chain, string repository, CancellationToken cancellationToken)
    {
        var files = ImmutableArray.CreateBuilder<ConfigFile>(chain.Count);

        foreach (var path in chain)
            files.Add(new(path, await TextAsync(path, cancellationToken).ConfigureAwait(false), !PathBoundary.Contains(repository, path)));

        return files.ToImmutable();
    }

    private static async Task<string> TextAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return new FileInfo(path).Length > TerseConfigFile.MaxBytes
                ? TerseConfigFile.Oversized(new FileInfo(path).Length)
                : await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}
