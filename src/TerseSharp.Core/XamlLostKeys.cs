namespace TerseSharp.Core;

public static class XamlLostKeys
{
    public static async Task<string[]> ReferencesAsync(LoadedWorkspace workspace, IReadOnlyList<string> files, TouchedLines touched, CancellationToken cancellationToken)
    {
        if (!touched.Sources.Any(path => Indexed(workspace.Root, path)))
            return [];

        var unresolved = Unresolved(workspace.Indexes.Xaml(), files, touched);

        if (unresolved.Count is 0)
            return [];

        var declared = await DeclaredAsync(workspace.Root, touched, cancellationToken).ConfigureAwait(false);

        return [.. unresolved.Where(site => declared.Contains(site.Key)).Select(site => site.File).Distinct(PathBoundary.Comparer)];
    }

    internal static async Task<HashSet<string>> DeclaredAsync(string root, TouchedLines touched, CancellationToken cancellationToken)
    {
        if (touched.Original is not { } original)
            return [];

        var before = await Task.WhenAll(touched.Sources.Where(path => Indexed(root, path)).Select(path => original(path, cancellationToken))).ConfigureAwait(false);

        return [with(StringComparer.Ordinal), .. before.OfType<string>().SelectMany(Keys)];
    }

    private static List<Site> Unresolved(XamlResourceGraph graph, IReadOnlyList<string> files, TouchedLines touched)
    {
        List<Site> found = [];

        if (graph.SkippedCount > 0)
            return found;

        foreach (var file in files)
        {
            if (graph.Record(file) is { } record && !touched.Touches(file))
                Collect(record, graph, found);
        }

        return found;
    }

    private static void Collect(XamlFileRecord record, XamlResourceGraph graph, List<Site> found)
    {
        foreach (var reference in record.References)
        {
            if (!graph.Declares(reference.Key))
                found.Add(new Site(record.FullPath, reference.Key));
        }
    }

    private static bool Indexed(string root, string path) =>
        XamlDocument.IsXaml(path) && !XamlFiles.IsExcluded(Path.GetFullPath(path, root), root);

    private static IEnumerable<string> Keys(string text) =>
        XamlDocument.Parse(string.Empty, text) is { IsOk: true, Value: { } document }
            ? document.Elements().Select(element => element.Key).OfType<string>()
            : [];

    private readonly record struct Site(string File, string Key);
}
