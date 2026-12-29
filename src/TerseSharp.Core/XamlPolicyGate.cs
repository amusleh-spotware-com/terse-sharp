namespace TerseSharp.Core;

internal static class XamlPolicyGate
{
    public static async Task<PolicyVerdict> VerdictAsync(LoadedWorkspace? workspace, PolicySource source, bool overridden, CancellationToken cancellationToken)
    {
        var (directory, display) = TextPolicyGate.Located(workspace?.Root, source.Path);
        var loaded = await PolicyCache.ForAsync(directory, cancellationToken).ConfigureAwait(false);
        var clean = PolicyVerdict.Clean with { Overridden = overridden, Notice = PolicySettings.Notice(loaded) };

        if (!Runs(loaded.Effective) || GeneratedCode.IsGenerated(directory, source.Path))
            return clean;

        return await ChangeAsync(workspace, source, display, cancellationToken).ConfigureAwait(false) is { After.Count: > 0 } change
            ? Judged(change, loaded.Effective, overridden) with { Notice = PolicySettings.Notice(loaded) }
            : clean;
    }

    private static bool Runs(PolicyOptions options) => options.Active && PolicyScope.MayEnforce(options, PolicyRule.XamlRules);

    private static PolicyVerdict Judged(XamlChange change, PolicyOptions options, bool overridden)
    {
        var scope = PolicyScope.For(options, change.Display);
        var introduced = change.Introduced(scope);

        return PolicyGate.Verdict(introduced, options, overridden) with
        {
            Relaxed = scope.Match is null ? [] : PolicyScope.Relaxed(change.Introduced(new(options.Unscoped, null)), introduced, options),
        };
    }

    private static async Task<XamlChange?> ChangeAsync(LoadedWorkspace? workspace, PolicySource source, string display, CancellationToken cancellationToken)
    {
        if (XamlDocument.Parse(source.Path, source.After) is not { IsOk: true, Value: { } after })
            return null;

        var home = XamlHome.Create(workspace);
        var current = await XamlFaults.ReadAsync(home, after, display, cancellationToken).ConfigureAwait(false);

        if (current.Count is 0 || string.IsNullOrWhiteSpace(source.Before))
            return new(display, [], current);

        return XamlDocument.Parse(source.Path, source.Before) is { IsOk: true, Value: { } before }
            ? new(display, await XamlFaults.ReadAsync(home, before, display, cancellationToken).ConfigureAwait(false), current)
            : null;
    }
}

internal sealed record XamlChange(string Display, IReadOnlyList<XamlFault> Before, IReadOnlyList<XamlFault> After)
{
    public PolicyFinding[] Introduced(PolicyScope scope) => scope.Options.Enforces(PolicyRule.XamlRules)
        ? [.. After.GroupBy(static fault => fault.Id).SelectMany(shape => PolicyGate.Introduced(Found(Before.Where(fault => string.Equals(fault.Id, shape.Key, StringComparison.Ordinal)), scope), Found(shape, scope)))]
        : [];

    private PolicyFinding[] Found(IEnumerable<XamlFault> faults, PolicyScope scope) => [.. faults.Select(fault => Finding(fault, scope))];

    private PolicyFinding Finding(XamlFault fault, PolicyScope scope) => new(
        PolicyRule.XamlRules,
        fault.Advisory ? PolicyAction.Warn : scope.Options.Limit(PolicyRule.XamlRules).Action,
        Display,
        fault.Line,
        1,
        fault.Element,
        fault.Message,
        "",
        "")
    {
        Fix = fault.Fix,
        Override = scope.Match?.Label(PolicyRule.XamlRules),
    };
}
