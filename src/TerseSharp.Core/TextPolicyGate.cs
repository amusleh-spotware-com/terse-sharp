using Microsoft.CodeAnalysis;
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
            else
                verdict = verdict.Joined(await PlainVerdictAsync(workspace?.Root, source, overridden, cancellationToken).ConfigureAwait(false));

            if (XamlDocument.IsXaml(source.Path))
                verdict = verdict.Joined(await XamlPolicyGate.VerdictAsync(workspace, source, overridden, cancellationToken).ConfigureAwait(false));
        }

        return verdict;
    }

    private static async Task<PolicyVerdict> VerdictAsync(string? root, PolicySource source, bool overridden, CancellationToken cancellationToken)
    {
        var (directory, display) = Located(root, source.Path);
        var loaded = await PolicyCache.ForAsync(directory, cancellationToken).ConfigureAwait(false);
        var options = loaded.Effective;

        if (!options.Active)
            return PolicyVerdict.Clean with { Overridden = overridden, Notice = PolicySettings.Notice(loaded) };

        var guarded = ProtectedPaths.Findings([display], options);

        if (GeneratedCode.IsGenerated(directory, source.Path))
            return PolicyGate.Verdict(guarded, options, overridden) with { Notice = PolicySettings.Notice(loaded) };

        var shared = new RuleContext(options, null) { Path = display, Token = cancellationToken };
        var introduced = Introduced(source, shared);

        return PolicyGate.Verdict([.. guarded, .. introduced], options, overridden) with
        {
            Notice = PolicySettings.Notice(loaded),
            Notes = Noted(shared),
            Relaxed = PolicyScope.Matched(options, display) is null ? [] : PolicyScope.Relaxed(Introduced(source, shared with { Options = options.Unscoped }), introduced, options),
        };
    }

    internal static (string Directory, string Display) Located(string? root, string path) =>
        root is { } workspaceRoot && PathBoundary.Contains(workspaceRoot, path)
            ? (workspaceRoot, PositionFormat.Relative(workspaceRoot, path))
            : (Path.GetDirectoryName(Path.GetFullPath(path)) ?? path, path);

    private static async Task<PolicyVerdict> PlainVerdictAsync(string? root, PolicySource source, bool overridden, CancellationToken cancellationToken)
    {
        var (directory, display) = Located(root, source.Path);
        var loaded = await PolicyCache.ForAsync(directory, cancellationToken).ConfigureAwait(false);
        var found = PlainFindings(source, display, loaded.Effective, cancellationToken);

        return PolicyGate.Verdict(found.Findings, loaded.Effective, overridden) with { Notice = PolicySettings.Notice(loaded), Notes = found.Notes };
    }

    internal static PolicyScan PlainFindings(PolicySource source, string display, PolicyOptions options, CancellationToken cancellationToken)
    {
        var scoped = PolicyScope.For(options, display);
        var context = new RuleContext(scoped.Options, null) { Path = display, Token = cancellationToken };
        var written = PolicyGate.Introduced(BannedTextRule.Findings(source.Before, context, scoped.Match), BannedTextRule.Findings(source.After, context, scoped.Match));

        return new([.. ProtectedPaths.Findings([display], options), .. written], Noted(context), []);
    }

    private static System.Collections.Immutable.ImmutableArray<string> Noted(RuleContext context) => [.. context.Notes.Keys.Order(StringComparer.Ordinal)];

    private static SyntaxNode Parsed(string text, CancellationToken cancellationToken) =>
        CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRoot(cancellationToken);

    private static IReadOnlyList<PolicyFinding> Inspected(SyntaxNode root, RuleContext shared)
    {
        var scoped = PolicyScope.For(shared.Options, shared.Path);

        return
        [
            .. PolicyService.Inspect(root, shared.Path, shared.Options),
            .. CodeRuleScan.Findings(root, shared with { Options = scoped.Options }, scoped.Match),
        ];
    }

    private static IReadOnlyList<PolicyFinding> Introduced(PolicySource source, RuleContext shared)
    {
        var before = Parsed(source.Before, shared.Token);
        var after = Parsed(source.After, shared.Token);
        var introduced = PolicyGate.Introduced(Inspected(before, shared), Inspected(after, shared));

        return TestScope.Judged(source.Owner, [.. introduced, .. StableNumbers.Findings(before, after, shared.Path, shared.Options)]);
    }
}
