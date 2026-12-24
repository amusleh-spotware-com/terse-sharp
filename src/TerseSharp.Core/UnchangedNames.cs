using System.Collections.Frozen;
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

        foreach (var file in found.Where(finding => JudgesAName(finding.Rule) && touched.CoversRecord(finding.Diagnostic())).GroupBy(finding => finding.Path, StringComparer.Ordinal))
        {
            var before = await original(file.Key, cancellationToken).ConfigureAwait(false) is { } text
                ? await NamedBeforeAsync(workspace, file.Key, text, cancellationToken).ConfigureAwait(false)
                : [];

            folded.AddRange(file.Where(finding => before.Contains(Identity(finding))).Select(finding => finding.Diagnostic()));
        }

        return folded is [] ? touched : touched.Folding(folded);
    }

    private static async Task<FrozenSet<string>> NamedBeforeAsync(LoadedWorkspace workspace, string path, string text, CancellationToken cancellationToken)
    {
        var options = (await PolicyCache.ForAsync(workspace.Root, cancellationToken).ConfigureAwait(false)).Effective;
        var root = await CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRootAsync(cancellationToken).ConfigureAwait(false);

        return PolicyService.Inspect(root, path, options).Where(finding => JudgesAName(finding.Rule)).Select(Identity).ToFrozenSet(StringComparer.Ordinal);
    }

    private static bool JudgesAName(PolicyRule rule) =>
        rule is PolicyRule.MethodNameLength or PolicyRule.MeaninglessSuffix or PolicyRule.Naming;

    private static string Identity(PolicyFinding finding) => finding.Key + "|" + finding.Measured;
}
