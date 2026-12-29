using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal static class UnchangedNames
{
    public static async Task<TouchedLines?> FoldedAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<PolicyFinding> found,
        TouchedLines? touched,
        CancellationToken cancellationToken)
    {
        if (touched?.Original is not { } original)
            return touched;

        var folded = new List<string>();

        foreach (var file in found.Where(finding => PolicyBaseline.Judges(finding.Rule) && touched.CoversRecord(finding.Diagnostic())).GroupBy(finding => finding.Path, StringComparer.Ordinal))
        {
            var before = await original(file.Key, cancellationToken).ConfigureAwait(false) is { } text
                ? await BeforeAsync(workspace, file.Key, text, cancellationToken).ConfigureAwait(false)
                : PolicyBaseline.Empty;

            folded.AddRange(file.Where(before.Held).Select(finding => finding.Diagnostic()));
        }

        return folded is [] ? touched : touched.Folding(folded);
    }

    private static async Task<PolicyBaseline> BeforeAsync(LoadedWorkspace workspace, string path, string text, CancellationToken cancellationToken)
    {
        var options = (await PolicyCache.ForAsync(workspace.Root, cancellationToken).ConfigureAwait(false)).Effective;
        var root = await CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRootAsync(cancellationToken).ConfigureAwait(false);

        return PolicyBaseline.From(PolicyService.Inspect(root, path, options));
    }
}
