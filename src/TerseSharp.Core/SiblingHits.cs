using System.Runtime.CompilerServices;

namespace TerseSharp.Core;

internal static class SiblingHits
{
    internal const int MinNameLength = 3;

    private const int MaxHits = 10;

    private const int MaxFiles = 3_000;

    private const long MaxBytes = 512 * 1024;

    private static readonly ConditionalWeakTable<IReadOnlyList<SiblingSolution>, SiblingFile[]> Listed = [];

    private static readonly EnumerationOptions Recursive = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    internal static async Task<List<string>> FindAsync(LoadedWorkspace workspace, IReadOnlyList<SiblingSolution> wider, string name, CancellationToken cancellationToken)
    {
        List<string> hits = [with(MaxHits + 1)];
        var candidates = Listed.GetValue(wider, static sought => [.. Candidates(sought).DistinctBy(static candidate => candidate.File, PathBoundary.Comparer).Take(MaxFiles + 1)]);
        string[] loose = [.. candidates.Take(MaxFiles).Select(static candidate => candidate.File).Where(file => workspace.Solution.GetDocumentIdsWithFilePath(file).IsEmpty)];
        var naming = (await workspace.Indexes.Words.Loose.NamingAsync(loose, table => table.Named(name), cancellationToken).ConfigureAwait(false)).ToHashSet(PathBoundary.Comparer);

        foreach (var (sibling, project, file) in candidates.Where(candidate => naming.Contains(candidate.File)))
        {
            if (hits.Count == MaxHits)
                return hits;

            if (await LineOfAsync(file, name, cancellationToken).ConfigureAwait(false) is { } line)
                hits.Add(Hit(workspace.Root, file, line, project, sibling));
        }

        return candidates.Length > MaxFiles && hits.Count < MaxHits ? [.. hits, Stopped(name)] : hits;
    }

    private static IEnumerable<SiblingFile> Candidates(IReadOnlyList<SiblingSolution> wider) =>
        from sibling in wider
        from project in sibling.MissingProjects
        from file in SourceFiles(project)
        select new SiblingFile(sibling, project, file);

    private static IEnumerable<string> SourceFiles(string project) =>
        Path.GetDirectoryName(project) is { } directory && Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles("*.cs", Recursive).Where(file => file.Length <= MaxBytes && WorkspaceFiles.ExcludedBy(file.FullName, directory) is null).Select(file => file.FullName)
            : [];

    private static async Task<int?> LineOfAsync(string file, string name, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
        var at = WholeWord(text, name);

        return at < 0 ? null : text.AsSpan(0, at).Count('\n') + 1;
    }

    private static int WholeWord(ReadOnlySpan<char> text, string name)
    {
        var offset = 0;

        while (text[offset..].IndexOf(name, StringComparison.Ordinal) is var found and >= 0)
        {
            var at = offset + found;

            if (!IsWordCharacter(text, at - 1) && !IsWordCharacter(text, at + name.Length))
                return at;

            offset = at + 1;
        }

        return -1;
    }

    private static bool IsWordCharacter(ReadOnlySpan<char> text, int index) =>
        (uint)index < (uint)text.Length && (char.IsLetterOrDigit(text[index]) || text[index] is '_');

    private static string Hit(string root, string file, int line, string project, SiblingSolution sibling) => string.Create(
        CultureInfo.InvariantCulture,
        $"HEURISTIC {PositionFormat.Relative(root, file)}:{line}  text match in {Path.GetFileNameWithoutExtension(project)} ({Path.GetFileName(sibling.SolutionPath)}), which is not loaded - verify it");

    private sealed record SiblingFile(SiblingSolution Sibling, string Project, string File);

    private static string Stopped(string name) => string.Create(
        CultureInfo.InvariantCulture,
        $"HEURISTIC text scan of those projects stopped after {MaxFiles} files - search_text query=\"{name}\" word=true covers the rest");
}
