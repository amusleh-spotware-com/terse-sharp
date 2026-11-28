namespace TerseSharp.Server;

internal static class ReplayCommits
{
    internal static async Task<string?> ResolveAsync(string root, string? ownGitDirectory, string gitRef, Dictionary<string, string?> commits, CancellationToken cancellationToken)
    {
        var scope = Scope(root, ownGitDirectory, gitRef);

        if (commits.TryGetValue(scope, out var known))
            return known;

        var commit = await GitRunner.ReadAsync(root, ["--no-optional-locks", "rev-parse", "--verify", "--quiet", "--end-of-options", gitRef + "^{commit}"], cancellationToken).ConfigureAwait(false);

        return commits[scope] = commit is { IsOk: true, Value: { } sha } ? sha.Trim() : null;
    }

    internal static string Scope(string root, string? ownGitDirectory, string gitRef) =>
        ownGitDirectory is null || gitRef.Contains(':', StringComparison.Ordinal) ? root : ownGitDirectory;
}
