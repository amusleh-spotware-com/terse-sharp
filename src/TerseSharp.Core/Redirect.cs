using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct Redirect(string Place, string Members)
{
    private const int Shown = 5;

    public static async Task<Redirect[]> FoundAsync(SolutionChange loaded, SolutionChange other, EditedSite[] sites, CancellationToken cancellationToken)
    {
        List<Redirect> found = [];

        foreach (var site in sites)
        {
            var before = await EditedSites.ReachedAsync(other.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false);
            var after = await EditedSites.ReachedAsync(other.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false);

            if (IsMoved(before, after, cancellationToken) && await KeptAsync(loaded, site, cancellationToken).ConfigureAwait(false))
                found.Add(new(await PlaceAsync(other, site, cancellationToken).ConfigureAwait(false), Described(before, after)));
        }

        return [.. found.DistinctBy(static redirect => redirect.Place, StringComparer.Ordinal)];
    }

    public static string Listed(Redirect[] found)
    {
        var more = found.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $", +{found.Length - Shown} more") : string.Empty;

        return string.Join(", ", found.Take(Shown).Select(static redirect => redirect.Place + " " + redirect.Members)) + more;
    }

    public static bool IsMoved(ISymbol? before, ISymbol? after, CancellationToken cancellationToken) =>
        before is not (null or IParameterSymbol or INamespaceSymbol) && !ReachedMembers.Same(before, after, cancellationToken);

    public static string Described(ISymbol? before, ISymbol? after) => $"{Shape(after)} instead of {Shape(before)}";

    private static async Task<bool> KeptAsync(SolutionChange loaded, EditedSite site, CancellationToken cancellationToken) => ReachedMembers.Same(
        await EditedSites.ReachedAsync(loaded.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false),
        await EditedSites.ReachedAsync(loaded.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false),
        cancellationToken);

    public static async Task<string> PlaceAsync(SolutionChange other, EditedSite site, CancellationToken cancellationToken)
    {
        if (other.After.GetDocument(site.Document) is not { } document)
            return string.Empty;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return string.Create(CultureInfo.InvariantCulture, $"{PositionFormat.Relative(other.Root, document.FilePath ?? document.Name)}:{text.Lines.GetLinePosition(site.After - 1).Line + 1}");
    }

    private static string Shape(ISymbol? symbol) => symbol?.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) ?? "nothing";
}
