using Microsoft.Build.Exceptions;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class RedirectedSites
{
    private const int Shown = 5;
    private const string Unevaluated = "a project did not evaluate or a file did not open";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    public static async Task<string?> EditNoteAsync(LoadAxes axes, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        if (tool is not ("rename_symbol" or "change_signature") || await EditedSites.OfAsync(change, cancellationToken).ConfigureAwait(false) is not { Length: > 0 } sites)
            return null;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        budget.CancelAfter(Budget);

        try
        {
            return await CheckedAsync(axes, change, sites, budget.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unchecked("it took over 5 s");
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return Unchecked(Unevaluated);
        }
    }

    internal static async Task<string?> CheckedAsync(LoadAxes axes, SolutionChange change, EditedSite[] sites, CancellationToken cancellationToken)
    {
        DocumentId[] documents = [.. sites.Select(static site => site.Document).Distinct()];

        if (await OtherConfiguration.EvaluatedAsync(change.Before, axes, documents, cancellationToken).ConfigureAwait(false) is not { } reached)
            return Unchecked(Unevaluated);

        var other = await OtherSources.OfAsync(change.Before, reached, cancellationToken).ConfigureAwait(false);

        if (ReferenceEquals(other, change.Before))
            return null;

        var edited = change with { Before = other, After = await EditedAsync(change, other, cancellationToken).ConfigureAwait(false) };

        return Described([.. await FoundAsync(change, edited, sites, cancellationToken).ConfigureAwait(false)], reached[0].Other.Build.Properties["Configuration"]);
    }

    private static async Task<Solution> EditedAsync(SolutionChange change, Solution other, CancellationToken cancellationToken)
    {
        var edited = other;

        foreach (var id in change.Changed)
        {
            if (other.GetDocument(id) is not null && change.After.GetDocument(id) is { } after)
                edited = edited.WithDocumentText(id, await after.GetTextAsync(cancellationToken).ConfigureAwait(false));
        }

        return edited;
    }

    private static async Task<IEnumerable<Redirect>> FoundAsync(SolutionChange loaded, SolutionChange other, EditedSite[] sites, CancellationToken cancellationToken)
    {
        List<Redirect> found = [];

        foreach (var site in sites)
        {
            var before = await EditedSites.ReachedAsync(other.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false);
            var after = await EditedSites.ReachedAsync(other.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false);

            if (before is not (null or IParameterSymbol) && !ReachedMembers.Same(before, after, cancellationToken) && await KeptAsync(loaded, site, cancellationToken).ConfigureAwait(false))
                found.Add(new(await PlaceAsync(loaded, site, cancellationToken).ConfigureAwait(false), $"{Shape(after)} instead of {Shape(before)}"));
        }

        return found.DistinctBy(static redirect => redirect.Place, StringComparer.Ordinal);
    }

    private static async Task<bool> KeptAsync(SolutionChange loaded, EditedSite site, CancellationToken cancellationToken) => ReachedMembers.Same(
        await EditedSites.ReachedAsync(loaded.Before.GetDocument(site.Document), site.Before, cancellationToken).ConfigureAwait(false),
        await EditedSites.ReachedAsync(loaded.After.GetDocument(site.Document), site.After, cancellationToken).ConfigureAwait(false),
        cancellationToken);

    private static async Task<string> PlaceAsync(SolutionChange loaded, EditedSite site, CancellationToken cancellationToken)
    {
        if (loaded.After.GetDocument(site.Document) is not { } document)
            return string.Empty;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return string.Create(CultureInfo.InvariantCulture, $"{PositionFormat.Relative(loaded.Root, document.FilePath ?? document.Name)}:{text.Lines.GetLinePosition(site.After - 1).Line + 1}");
    }

    private static string Shape(ISymbol? symbol) => symbol?.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) ?? "nothing";

    private static string? Described(Redirect[] found, string configuration)
    {
        if (found is [])
            return null;

        var more = found.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $", +{found.Length - Shown} more") : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"WARNING {found.Length} changed line(s) reach another member in the {configuration} build: {string.Join(", ", found.Take(Shown).Select(static redirect => redirect.Place + " " + redirect.Members))}{more} - load_workspace configuration={configuration} shows them");
    }

    private static string Unchecked(string reason) =>
        "NOTE the other configuration was not checked for the lines this edit changed: " + reason + "; load_workspace configuration= loads it";

    private readonly record struct Redirect(string Place, string Members);
}
