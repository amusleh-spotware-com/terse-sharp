namespace TerseSharp.Core;

public static class MarkupGate
{
    public static bool Checks(string path) => ResxIndex.IsResource(path) || XamlDocument.IsXaml(path);

    public static string[] Under(LoadedWorkspace workspace, string scope)
    {
        var glob = FileGlob.Compile(TextSearchService.DirectoryGlob(workspace.Root, Relative(workspace.Root, scope)));
        var found = new List<string>();

        foreach (var path in workspace.Indexes.Paths().Paths)
        {
            if (Checks(path.RelativePath) && glob.MatchesRelative(path.RelativePath))
                found.Add(path.FullPath);
        }

        return [.. found];
    }

    public static async Task<MarkupVerdict> RunAsync(LoadedWorkspace workspace, IReadOnlyList<string> files, TouchedLines? touched, CancellationToken cancellationToken)
    {
        var index = workspace.Indexes.Resx();
        string[] resources = [.. files.Where(ResxIndex.IsResource)];
        string[] linted = [.. resources.Where(file => index.FamilyOf(file) is not { Kind: ResxKind.WinForms })];
        string[] markup = [.. files.Where(XamlDocument.IsXaml)];
        var found = await WithDroppedKeysAsync([.. Markup(workspace, markup, touched)], workspace.Root, touched, cancellationToken).ConfigureAwait(false);

        found.AddRange(Unreadable(workspace.Root, index, [.. linted.Union(linted.Select(index.FamilyOf).OfType<ResxFamily>().Select(family => family.Neutral.Path), PathBoundary.Comparer)]));
        found.AddRange(await ResourcesAsync(workspace, linted, touched, cancellationToken).ConfigureAwait(false));

        return new MarkupVerdict(
            linted.Length,
            markup.Length,
            [.. found.Where(finding => finding.Introduced).Select(finding => finding.Text)],
            found.Count(finding => !finding.Introduced),
            resources.Length - linted.Length);
    }

    private static IEnumerable<Judged> Unreadable(string root, ResxIndex index, string[] files) => files
        .Select(file => (Path: file, Read: index.Read(file)))
        .Where(file => !file.Read.IsOk)
        .Select(file => new Judged(string.Concat(PositionFormat.Relative(root, file.Path), "  RESX000  ", file.Read.Error!.Message), Introduced: true));

    private static string Relative(string root, string scope) =>
        Path.IsPathRooted(scope) ? Path.GetRelativePath(root, scope) : scope;

    private static IEnumerable<Judged> Markup(LoadedWorkspace workspace, string[] files, TouchedLines? touched)
    {
        foreach (var file in files)
        {
            var issues = XamlService.IssuesOf(workspace, file);

            if (!issues.IsOk)
            {
                yield return new Judged(string.Concat(PositionFormat.Relative(workspace.Root, file), "  XAML000  ", issues.Error!.Message), Introduced: true);

                continue;
            }

            foreach (var issue in issues.Value!)
                yield return new Judged(issue.Text, touched?.Covers(file, issue.Line) is not false, issue.Missing);
        }
    }

    private static async Task<List<Judged>> ResourcesAsync(LoadedWorkspace workspace, string[] files, TouchedLines? touched, CancellationToken cancellationToken)
    {
        var index = workspace.Indexes.Resx();
        var judged = new List<Judged>();

        foreach (var family in files.Select(index.FamilyOf).OfType<ResxFamily>().Distinct())
        {
            foreach (var finding in ResxValidation.FindingsOf(index, family).Where(finding => InScope(finding, family, files, workspace.Root)))
            {
                var introduced = touched is null || await IntroducedAsync(new FamilyChange(index, family, touched), finding, cancellationToken).ConfigureAwait(false);

                judged.Add(new Judged(ResxValidation.Describe(finding), introduced));
            }
        }

        return judged;
    }

    private static bool InScope(ResxFinding finding, ResxFamily family, string[] files, string root) =>
        files.Contains(family.Neutral.Path, PathBoundary.Comparer)
        || files.Contains(Path.GetFullPath(finding.Relative, root), PathBoundary.Comparer);

    private static async Task<bool> IntroducedAsync(FamilyChange change, ResxFinding finding, CancellationToken cancellationToken)
    {
        foreach (var file in change.Family.Files.Where(file => file == change.Family.Neutral || string.Equals(file.Relative, finding.Relative, StringComparison.OrdinalIgnoreCase)))
        {
            if (change.Index.Read(file.Path) is not { IsOk: true, Value: { } document } || CoversKey(document, finding.Key, file.Path, change.Touched))
                return true;

            if (document.Find(finding.Key) is null && change.Touched.Touches(file.Path) && await HeldAsync(change.Touched, file, finding.Key, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }

    private static bool CoversKey(ResxDocument document, string key, string path, TouchedLines touched) =>
        document.All(key).Any(entry => Enumerable
            .Range(entry.Line, document.Text.AsSpan(entry.Start, entry.Length).Count('\n') + 1)
            .Any(line => touched.Covers(path, line)));

    private static async Task<bool> HeldAsync(TouchedLines touched, ResxFile file, string key, CancellationToken cancellationToken)
    {
        var text = touched.Original is { } original ? await original(file.Relative, cancellationToken).ConfigureAwait(false) : null;

        return text is null || ResxDocument.Parse(file.Relative, text) is not { IsOk: true, Value: { } before } || before.Find(key) is not null;
    }

    private readonly record struct Judged(string Text, bool Introduced, string? Missing = null);

    private readonly record struct FamilyChange(ResxIndex Index, ResxFamily Family, TouchedLines Touched);

    private static async Task<List<Judged>> WithDroppedKeysAsync(List<Judged> found, string root, TouchedLines? touched, CancellationToken cancellationToken)
    {
        if (touched is not { Original: { } original } || !found.Exists(static finding => finding is { Introduced: false, Missing: not null }))
            return found;

        var before = await Task.WhenAll(touched.Sources.Where(path => Indexed(root, path)).Select(path => original(path, cancellationToken))).ConfigureAwait(false);
        HashSet<string> declared = [with(StringComparer.Ordinal), .. before.OfType<string>().SelectMany(DeclaredKeys)];

        return found.ConvertAll(finding => finding.Missing is { } key && declared.Contains(key) ? finding with { Introduced = true } : finding);
    }

    private static bool Indexed(string root, string path) =>
        XamlDocument.IsXaml(path) && !XamlFiles.IsExcluded(Path.GetFullPath(path, root), root);

    private static IEnumerable<string> DeclaredKeys(string text) =>
        XamlDocument.Parse(string.Empty, text) is { IsOk: true, Value: { } document }
            ? document.Elements().Select(element => element.Key).OfType<string>()
            : [];
}

public sealed record MarkupVerdict(int Resources, int Markup, string[] Findings, int PreExisting, int Designer)
{
    private const int Shown = 50;

    public bool Clean => Findings.Length is 0;

    public override string ToString() => string.Join('\n', [.. Resources + Markup is 0 ? [] : new[] { Head() }, .. Findings.Take(Shown), .. Clipped(), .. Unlinted()]);

    private string[] Unlinted() => Designer is 0
        ? []
        : [string.Create(CultureInfo.InvariantCulture, $"skipped {Designer} WinForms designer resource file(s) - no rule applies to them")];

    private string Head() => string.Create(
        CultureInfo.InvariantCulture,
        $"{(Clean ? "clean" : "FAILED")}  validated={Resources + Markup} ({Validators()}) remaining={Findings.Length}{(PreExisting is 0 ? string.Empty : "  preExisting=")}{(PreExisting is 0 ? string.Empty : PreExisting.ToString(CultureInfo.InvariantCulture))}");

    private string Validators() => string.Join(
        ", ",
        new[] { Counted("resx_validate", Resources), Counted("xaml_validate", Markup) }.OfType<string>());

    private string[] Clipped() => Findings.Length <= Shown
        ? []
        : [string.Create(CultureInfo.InvariantCulture, $"{Shown} of {Findings.Length} shown - run the validator named above on one file for the rest")];

    private static string? Counted(string validator, int files) =>
        files is 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{validator} {files}");
}
