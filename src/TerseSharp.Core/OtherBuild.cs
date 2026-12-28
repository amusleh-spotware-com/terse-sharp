using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal readonly record struct OtherBuild(Solution Solution, string[] Paths)
{
    private const string Debug = "DEBUG";
    private const string Release = "RELEASE";

    public static async Task<OtherBuild?> CompilingAsync(Solution loaded, InactiveSite[] sites, CancellationToken cancellationToken)
    {
        var other = sites is [] ? loaded : Swapped(loaded);
        HashSet<string> paths = [with(PathBoundary.Comparer)];

        foreach (var site in ReferenceEquals(other, loaded) ? [] : sites)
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

    private static Solution Swapped(Solution loaded)
    {
        var other = loaded;

        foreach (var project in loaded.Projects)
        {
            if (project.ParseOptions is CSharpParseOptions options && Symbols([.. options.PreprocessorSymbolNames]) is { } symbols)
                other = other.WithProjectParseOptions(project.Id, options.WithPreprocessorSymbols(symbols));
        }

        return other;
    }

    internal static string[]? Symbols(string[] symbols) => (symbols.Contains(Debug), symbols.Contains(Release)) switch
    {
        (true, false) => [.. symbols.Where(static symbol => symbol is not Debug), Release],
        (false, true) => [.. symbols.Where(static symbol => symbol is not Release), Debug],
        _ => null,
    };
}
