using System.Collections.Frozen;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class WorkspaceSync
{
    private FrozenSet<string> inputs = [];

    internal static IEnumerable<string> InputsOf(Solution solution, string root) => solution.Projects
        .SelectMany(static project => project.AdditionalDocuments.Concat<TextDocument>(project.AnalyzerConfigDocuments))
        .Select(static document => document.FilePath)
        .OfType<string>()
        .Where(path => Classify(path) is null or ChangeKind.Project && StampSweep.Tracked(path, root))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    internal void Feed(IEnumerable<string> files) => inputs = files.Select(Path.GetFullPath).ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private ChangeKind? KindOf(string path) =>
        Classify(path) ?? (inputs.Contains(Path.GetFullPath(path)) ? ChangeKind.Project : null);
}
