using Microsoft.Build.Exceptions;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class RedirectedSites
{
    private const int Shown = 5;
    private const string Unevaluated = "a project did not evaluate or a file did not open";
    private const string EditedLines = "the lines this edit changed";
    private const string Unproven = "NOTE the other configuration was not checked for ";

    public static async Task<string?> EditNoteAsync(LoadAxes axes, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        if (tool is not ("rename_symbol" or "change_signature"))
            return null;

        var sites = await EditedSites.OfAsync(change, cancellationToken).ConfigureAwait(false);
        var names = await NamedSites.NamesAsync(change, tool, cancellationToken).ConfigureAwait(false);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        budget.CancelAfter(ConfigurationBuilds.Budget);

        var changed = sites is [] ? null : await WithinBudgetAsync(CheckedAsync(axes, change, sites, budget.Token), EditedLines, cancellationToken).ConfigureAwait(false);

        return (names, changed) switch
        {
            ([], _) => changed,
            (_, { } note) when note.StartsWith(Unproven, StringComparison.Ordinal) => note.Replace(EditedLines, EditedLines + " and " + Naming(names), StringComparison.Ordinal),
            _ => NamedLines.Joined(changed, await WithinBudgetAsync(NamedAsync(axes, change, sites, names, budget.Token), Naming(names), cancellationToken).ConfigureAwait(false)),
        };
    }

    internal static Task<string?> CheckedAsync(LoadAxes axes, SolutionChange change, EditedSite[] sites, CancellationToken cancellationToken) =>
        ReportedAsync(axes, change, new("changed", EditedLines, [.. sites.Select(static site => site.Document).Distinct()], (_, _) => Task.FromResult(sites)), cancellationToken);

    private static async Task<string?> NamedAsync(LoadAxes axes, SolutionChange change, EditedSite[] edited, string[] names, CancellationToken cancellationToken)
    {
        DocumentId[] documents = [.. change.Changed, .. await NamedSites.HoldersAsync(change, names, cancellationToken).ConfigureAwait(false)];

        return await ReportedAsync(axes, change, new("unchanged", Naming(names), documents, (other, token) => UnchangedAsync(other, documents, names, edited, token)), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<EditedSite[]> UnchangedAsync(SolutionChange other, DocumentId[] documents, string[] names, EditedSite[] edited, CancellationToken cancellationToken)
    {
        var touched = edited.Select(static site => (site.Document, site.Before)).ToHashSet();
        var named = await NamedSites.OfAsync(other, documents, names, cancellationToken).ConfigureAwait(false);

        return Array.FindAll(named, site => !touched.Contains((site.Document, site.Before)));
    }

    private static string Naming(string[] names) => "the unchanged lines that name " + string.Join(" or ", names.Take(Shown));

    private static async Task<string?> WithinBudgetAsync(Task<string?> check, string lines, CancellationToken cancellationToken)
    {
        try
        {
            return await check.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unchecked(lines, "it took over 5 s");
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return Unchecked(lines, Unevaluated);
        }
    }

    private static async Task<string?> ReportedAsync(LoadAxes axes, SolutionChange change, LineSet lines, CancellationToken cancellationToken)
    {
        if (await OtherConfiguration.EvaluatedAsync(change.Before, axes, lines.Documents, cancellationToken).ConfigureAwait(false) is not { } reached)
            return Unchecked(lines.Scope, Unevaluated);

        var other = await OtherSources.OfAsync(change.Before, reached, cancellationToken).ConfigureAwait(false);

        if (ReferenceEquals(other, change.Before))
            return null;

        var edited = change with { Before = other, After = await EditedAsync(change, other, cancellationToken).ConfigureAwait(false) };
        var sites = await lines.SitesAsync(edited, cancellationToken).ConfigureAwait(false);

        return Described(await Redirect.FoundAsync(change, edited, sites, cancellationToken).ConfigureAwait(false), lines.Kind, reached[0].Other.Build.Properties["Configuration"]);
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

    private static string? Described(Redirect[] found, string kind, string configuration)
    {
        if (found is [])
            return null;

        var more = found.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $", +{found.Length - Shown} more") : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"WARNING {found.Length} {kind} line(s) reach another member in the {configuration} build: {string.Join(", ", found.Take(Shown).Select(static redirect => redirect.Place + " " + redirect.Members))}{more} - load_workspace configuration={configuration} shows them");
    }

    private static string Unchecked(string lines, string reason) =>
        Unproven + lines + ": " + reason + "; load_workspace configuration= loads it";

    private readonly record struct LineSet(string Kind, string Scope, DocumentId[] Documents, Func<SolutionChange, CancellationToken, Task<EditedSite[]>> SitesAsync);
}
