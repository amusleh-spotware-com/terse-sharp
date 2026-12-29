using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct OtherBuild(Solution Solution, string[] Paths)
{
    private const string Debug = "DEBUG";
    private const string Release = "RELEASE";

    public static async Task<OtherBuild?> CompilingAsync(Solution loaded, LoadAxes axes, InactiveSite[] sites, CancellationToken cancellationToken)
    {
        if (sites is [] || await OtherConfiguration.OfAsync(loaded, axes, sites, cancellationToken).ConfigureAwait(false) is not { } other)
            return null;

        HashSet<string> paths = [with(PathBoundary.Comparer)];

        foreach (var site in sites)
        {
            if (other.GetDocument(site.Document)?.FilePath is { } path && !paths.Contains(path) && await CompilesAsync(other, path, site, cancellationToken).ConfigureAwait(false))
                paths.Add(path);
        }

        return paths.Count is 0 ? null : new(other, [.. paths]);
    }

    private static async Task<bool> CompilesAsync(Solution other, string path, InactiveSite site, CancellationToken cancellationToken)
    {
        foreach (var twin in other.GetDocumentIdsWithFilePath(path).Select(other.GetDocument).OfType<Document>())
        {
            if (await twin.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root && !Array.Exists(InactiveIndex.Names(root), name => name.Line == site.Line && name.Name == site.Name))
                return true;
        }

        return false;
    }

    internal static string[]? Symbols(string[] symbols) => (symbols.Contains(Debug), symbols.Contains(Release)) switch
    {
        (true, false) => [.. symbols.Where(static symbol => symbol is not Debug), Release],
        (false, true) => [.. symbols.Where(static symbol => symbol is not Release), Debug],
        _ => null,
    };
}
