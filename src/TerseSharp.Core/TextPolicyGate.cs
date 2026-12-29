using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

public static class TextPolicyGate
{
    public static async Task<PolicyVerdict> EvaluateAsync(
        LoadedWorkspace? workspace,
        IReadOnlyList<PolicySource> sources,
        bool overridden,
        CancellationToken cancellationToken)
    {
        var verdict = PolicyVerdict.Clean with { Overridden = overridden };

        foreach (var source in sources.Where(static source => !string.Equals(source.Before, source.After, StringComparison.Ordinal)))
        {
            if (SourceFile.IsCSharp(source.Path))
                verdict = verdict.Joined(await VerdictAsync(workspace?.Root, source with { Owner = TestScope.OwnerOf(workspace?.Solution, source.Path) }, overridden, cancellationToken).ConfigureAwait(false));
            else if (XamlDocument.IsXaml(source.Path))
                verdict = verdict.Joined(await XamlPolicyGate.VerdictAsync(workspace, source, overridden, cancellationToken).ConfigureAwait(false));
        }

        return verdict;
    }

    private static async Task<PolicyVerdict> VerdictAsync(string? root, PolicySource source, bool overridden, CancellationToken cancellationToken)
    {
        var (directory, display) = Located(root, source.Path);
        var loaded = await PolicyCache.ForAsync(directory, cancellationToken).ConfigureAwait(false);
        var options = loaded.Effective;

        if (!options.Active || GeneratedCode.IsGenerated(directory, source.Path))
            return PolicyVerdict.Clean with { Overridden = overridden, Notice = PolicySettings.Notice(loaded) };

        var introduced = Introduced(source, display, options, cancellationToken);

        return new PolicyVerdict(
            [.. introduced.Where(finding => finding.Action is PolicyAction.Reject)],
            [.. introduced.Where(finding => finding.Action is PolicyAction.Warn)],
            options.AllowOverride,
            overridden,
            PolicySettings.Notice(loaded))
        {
            Relaxed = PolicyScope.Matched(options, display) is null ? [] : PolicyScope.Relaxed(Introduced(source, display, options.Unscoped, cancellationToken), introduced, options),
        };
    }

    internal static (string Directory, string Display) Located(string? root, string path) =>
        root is { } workspaceRoot && PathBoundary.Contains(workspaceRoot, path)
            ? (workspaceRoot, PositionFormat.Relative(workspaceRoot, path))
            : (Path.GetDirectoryName(Path.GetFullPath(path)) ?? path, path);

    private static IReadOnlyList<PolicyFinding> Inspected(string text, string display, PolicyOptions options, CancellationToken cancellationToken)
    {
        var root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRoot(cancellationToken);
        var scoped = PolicyScope.For(options, display);

        return
        [
            .. PolicyService.Inspect(root, display, options),
            .. CodeRuleScan.Findings(root, new RuleContext(scoped.Options, null) { Path = display, Token = cancellationToken }, scoped.Match),
        ];
    }

    private static IReadOnlyList<PolicyFinding> Introduced(PolicySource source, string display, PolicyOptions options, CancellationToken cancellationToken)
    {
        var held = Inspected(source.Before, display, options, cancellationToken);
        var introduced = PolicyGate.Introduced(held, Inspected(source.After, display, options, cancellationToken));

        return TestScope.Judged(source.Owner, PolicyMoves.Settled(source, display, held, introduced, cancellationToken));
    }
}
