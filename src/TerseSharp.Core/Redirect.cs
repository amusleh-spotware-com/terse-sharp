using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct Redirect(string Place, string Members)
{
    public static async Task<Redirect[]> FoundAsync(SolutionChange loaded, SolutionChange other, EditedSite[] sites, CancellationToken cancellationToken)
    {
        List<Redirect> found = [];

        foreach (var site in sites)
        {
            var before = await EditedSites.ReachedAsync(other.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false);
            var after = await EditedSites.ReachedAsync(other.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false);

            if (before is not (null or IParameterSymbol) && !ReachedMembers.Same(before, after, cancellationToken) && await KeptAsync(loaded, site, cancellationToken).ConfigureAwait(false))
                found.Add(new(await PlaceAsync(other, site, cancellationToken).ConfigureAwait(false), $"{Shape(after)} instead of {Shape(before)}"));
        }

        return [.. found.DistinctBy(static redirect => redirect.Place, StringComparer.Ordinal)];
    }

    private static async Task<bool> KeptAsync(SolutionChange loaded, EditedSite site, CancellationToken cancellationToken) => ReachedMembers.Same(
        await EditedSites.ReachedAsync(loaded.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false),
        await EditedSites.ReachedAsync(loaded.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false),
        cancellationToken);

    private static async Task<string> PlaceAsync(SolutionChange other, EditedSite site, CancellationToken cancellationToken)
    {
        if (other.After.GetDocument(site.Document) is not { } document)
            return string.Empty;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return string.Create(CultureInfo.InvariantCulture, $"{PositionFormat.Relative(other.Root, document.FilePath ?? document.Name)}:{text.Lines.GetLinePosition(site.After - 1).Line + 1}");
    }

    private static string Shape(ISymbol? symbol) => symbol?.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) ?? "nothing";
}
