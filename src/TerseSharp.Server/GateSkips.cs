namespace TerseSharp.Server;

internal readonly record struct GateTargets(string? Path, string?[]? Paths, string[] Markup, string[] Skipped, string[] Swept)
{
    private bool Scoped => Path is not null || Paths is not null;

    public async Task<GateTargets> NarrowedAsync(LoadedWorkspace workspace, TouchedLines? touched, CancellationToken cancellationToken) => (touched, Scoped) switch
    {
        (null, false) => this,
        (null, true) => Adding(Swept),
        _ => Adding([.. Swept.Where(touched.Touches), .. await XamlLostKeys.ReferencesAsync(workspace, Swept, touched, cancellationToken).ConfigureAwait(false)]),
    };

    private GateTargets Adding(string[] files) => this with { Markup = [.. Markup.Union(files, PathBoundary.Comparer)] };

    public bool Empty => Path is null && Paths is null && Markup.Length + Skipped.Length > 0;
}

internal static class GateSkips
{
    public static GateTargets Split(LoadedWorkspace workspace, string? path, string?[]? paths, bool changedFiles)
    {
        var aside = new Aside([], [], changedFiles && path is null && paths is null ? [.. MarkupGate.Under(workspace, "**")] : []);
        var keptPath = Kept(workspace, path, aside);
        string?[]? keptPaths = paths is null ? null : [.. paths.Select(entry => (Asked: entry, Kept: Kept(workspace, entry, aside))).Where(entry => entry.Kept is not null || entry.Asked is null).Select(entry => entry.Kept)];

        return new(
            keptPath,
            keptPaths is { Length: 0 } ? null : keptPaths,
            [.. aside.Markup.Distinct(PathBoundary.Comparer)],
            [.. aside.Skipped],
            [.. aside.Swept]);
    }

    public static async Task<string> AnswerAsync(LoadedWorkspace workspace, GateTargets targets, TouchedLines? touched, CancellationToken cancellationToken) =>
        targets.Markup is []
            ? Skipped(targets.Skipped)
            : Joined((await MarkupGate.RunAsync(workspace, targets.Markup, touched, cancellationToken).ConfigureAwait(false)).ToString(), targets.Skipped);

    public static async Task<Result<string>> GatedAsync(LoadedWorkspace workspace, GateRequest request, GateTargets targets, CancellationToken cancellationToken)
    {
        if (targets.Markup.Length > 0 && request.Changed && DocumentScope.Select(workspace, null, changedOnly: true) is [])
            return Result.Ok(await AnswerAsync(workspace, targets, request.Touched, cancellationToken).ConfigureAwait(false));

        var verdict = await GateService.RunAsync(workspace, request, cancellationToken).ConfigureAwait(false);

        if (!verdict.IsOk || targets.Markup.Length + targets.Skipped.Length is 0)
            return verdict;

        if (targets.Markup is [])
            return Result.Ok(Joined(verdict.Value!, targets.Skipped));

        var markup = await MarkupGate.RunAsync(workspace, targets.Markup, request.Touched, cancellationToken).ConfigureAwait(false);

        return Result.Ok(Joined(markup.Clean ? verdict.Value! + "\n" + markup : markup + "\n" + verdict.Value, targets.Skipped));
    }

    private static string Joined(string verdict, string[] skipped) =>
        skipped is [] ? verdict : verdict + "\n" + Skipped(skipped);

    private static string Skipped(string[] skipped) =>
        string.Create(CultureInfo.InvariantCulture, $"skipped {skipped.Length} file(s) no project compiles as C# - {SkipCheckers.Named(skipped)}");

    private static string? Kept(LoadedWorkspace workspace, string? entry, Aside aside)
    {
        if (entry is not { Length: > 0 } scope)
            return entry;

        if (NamesOneOtherFile(workspace, scope))
        {
            var full = Path.GetFullPath(scope, workspace.Root);

            (MarkupGate.Checks(full) ? aside.Markup : aside.Skipped).Add(full);

            return null;
        }

        if (SourceFile.IsCSharp(scope) && !scope.AsSpan().ContainsAny('*', '?', '{'))
            return scope;

        var matched = MarkupGate.Under(workspace, scope);
        var compiled = DocumentScope.Select(workspace, scope, changedOnly: false).Length > 0;

        (compiled ? aside.Swept : aside.Markup).AddRange(matched);

        return compiled || matched is [] ? scope : null;
    }

    private static bool NamesOneOtherFile(LoadedWorkspace workspace, string entry) =>
        entry.AsSpan().IndexOfAny('*', '?', '{') < 0
        && !SourceFile.IsCSharp(entry)
        && File.Exists(Path.GetFullPath(entry, workspace.Root))
        && DocumentLookup.Find(workspace, entry) is null;

    private readonly record struct Aside(List<string> Markup, List<string> Skipped, List<string> Swept);
}
