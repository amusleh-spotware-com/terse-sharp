using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed record XamlRenameResult(int Files, int Sites, IReadOnlyList<XamlUsage> Skipped);

public static class XamlRename
{
    private const string Exact = "EXACT";

    public static async Task<XamlRenameResult> Apply(LoadedWorkspace workspace, ISymbol symbol, string newName, bool dryRun)
    {
        var usages = XamlUsageService.Find(workspace, symbol, newName);
        var exact = usages.Where(usage => usage.Confidence is Exact).ToArray();
        var skipped = usages.Where(usage => usage.Confidence is not Exact).ToArray();
        var files = exact.Select(usage => usage.File).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        if (!dryRun)
        {
            foreach (var file in files)
                await Rewrite(Path.Combine(workspace.Root, file), exact.Where(usage => Same(usage.File, file))).ConfigureAwait(false);
        }

        return new XamlRenameResult(files.Length, exact.Length, skipped);
    }

    internal static async Task<IReadOnlyList<PolicySource>> RewritesAsync(LoadedWorkspace workspace, ISymbol symbol, string newName, CancellationToken cancellationToken)
    {
        List<PolicySource> rewrites = [];

        foreach (var usages in XamlUsageService.Find(workspace, symbol, newName).Where(static usage => usage.Confidence is Exact).GroupBy(static usage => usage.File, StringComparer.OrdinalIgnoreCase))
        {
            var full = Path.Combine(workspace.Root, usages.Key);
            var text = await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false);

            rewrites.Add(new(full, text, Rewritten(text, usages)));
        }

        return rewrites;
    }

    internal static Task<TerseError?> UnencodableAsync(LoadedWorkspace workspace, IReadOnlyList<PolicySource> rewrites, string newName, CancellationToken cancellationToken) =>
        EncodingGate.RefusalAsync(rewrites.Select(rewrite => new EncodedWrite(rewrite.Path, PositionFormat.Relative(workspace.Root, rewrite.Path), newName)), cancellationToken);

    private static async Task Rewrite(string full, IEnumerable<XamlUsage> usages) =>
        await AtomicWrite.TextAsync(full, Rewritten(await EncodedFile.TextAsync(full, CancellationToken.None).ConfigureAwait(false), usages)).ConfigureAwait(false);

    private static string Rewritten(string text, IEnumerable<XamlUsage> usages) => usages
        .Where(static usage => !Same(usage.Text, usage.Replacement))
        .Aggregate(text, static (current, usage) => current.Replace('"' + usage.Text + '"', '"' + usage.Replacement + '"', StringComparison.Ordinal));

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
