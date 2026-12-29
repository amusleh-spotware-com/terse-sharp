namespace TerseSharp.Core;

internal static class WriteRefusal
{
    public static async Task<TerseError?> ForFilesAsync(string root, IEnumerable<string> files, CancellationToken cancellationToken) =>
        Refused(await JudgedAsync(root, files, [], overridden: false, cancellationToken).ConfigureAwait(false));

    public static async Task<TerseError?> ForWritesAsync(string root, IEnumerable<PolicySource> writes, CancellationToken cancellationToken) =>
        Refused(await JudgedAsync(root, [], writes, overridden: false, cancellationToken).ConfigureAwait(false));

    public static async Task<PolicyVerdict> JudgedAsync(string root, IEnumerable<string> files, IEnumerable<PolicySource> writes, bool overridden, CancellationToken cancellationToken)
    {
        var options = (await PolicyCache.ForAsync(root, cancellationToken).ConfigureAwait(false)).Effective;

        if (options.Bans is { Paths.IsEmpty: true, Texts.IsEmpty: true })
            return PolicyVerdict.Clean;

        var written = writes
            .Where(static write => !string.Equals(write.Before, write.After, StringComparison.Ordinal))
            .SelectMany(write => TextPolicyGate.PlainFindings(write, Shown(root, write.Path), options, cancellationToken).Findings);
        var findings = ProtectedPaths.Findings(files.Select(file => Shown(root, file)), options).Concat(written).DistinctBy(static finding => (finding.Key, finding.Line));

        return PolicyGate.Verdict([.. findings], options, overridden);
    }

    private static string Shown(string root, string file) => PositionFormat.Relative(root, Path.GetFullPath(file));

    private static TerseError? Refused(PolicyVerdict verdict) => verdict.Rejected is [var refused, ..]
        ? new TerseError(TerseErrorCode.PolicyViolation, "nothing was written: " + refused.Render(), refused.Remedy + Origin(refused.Rule))
        : null;

    private static string Origin(PolicyRule rule) => rule is PolicyRule.ProtectedPaths
        ? " - bans.paths in .terse.json lists the file"
        : " - bans.text in .terse.json lists the text";
}
