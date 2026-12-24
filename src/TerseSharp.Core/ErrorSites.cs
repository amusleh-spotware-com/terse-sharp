using System.Collections.Concurrent;
namespace TerseSharp.Core;

internal static class ErrorSites
{
    private const int Shown = 3;

    private const string NoFile = "(no file)";

    public static string? Describe(IReadOnlyDictionary<string, int> errors, int introduced, IReadOnlySet<string>? phantoms = null)
    {
        if (errors.Count is 0 || introduced > 0)
            return null;

        var ranked = PerFile(errors);
        var shown = string.Join(", ", ranked.Take(Shown).Select(site => string.Create(CultureInfo.InvariantCulture, $"{site.File} {site.Count}{site.Ids}")));
        var more = ranked.Length > Shown ? string.Create(CultureInfo.InvariantCulture, $" +{ranked.Length - Shown} more file(s)") : string.Empty;

        return string.Concat("errors in scope: ", shown, more, Unreal(errors, phantoms));
    }

    private static string? Unreal(IReadOnlyDictionary<string, int> errors, IReadOnlySet<string>? phantoms)
    {
        var unreal = phantoms is null ? 0 : errors.Where(entry => phantoms.Contains(entry.Key)).Sum(entry => entry.Value);
        var total = errors.Values.Sum();

        return unreal is 0
            ? null
            : string.Create(CultureInfo.InvariantCulture, $" - {(unreal == total ? "all" : unreal.ToString(CultureInfo.InvariantCulture))} {Phantom}: the last green build compiled this code without them, so only the loaded model raises them");
    }

    private static readonly ConcurrentDictionary<string, string> Previous = new(PathBoundary.Comparer);

    private static string? Swapped(string root, string? sites)
    {
        Previous.TryRemove(root, out var previous);

        if (sites is not null)
            Previous[root] = sites;

        return previous;
    }

    private const int IntroducedShown = 5;

    public static string Introduced(Dictionary<string, int> before, Dictionary<string, int> after)
    {
        string[] appeared = [.. after.Where(entry => entry.Value > before.GetValueOrDefault(entry.Key)).Select(entry => entry.Key).Order(StringComparer.Ordinal)];

        if (appeared.Length is 0)
            return string.Empty;

        var count = appeared.Sum(key => after[key] - before.GetValueOrDefault(key));
        var named = string.Join('\n', appeared.Take(IntroducedShown));
        var clipped = appeared.Length > IntroducedShown ? "\nget_diagnostics lists the rest" : string.Empty;

        return string.Create(CultureInfo.InvariantCulture, $"\nWARNING introduced errors=+{count}, landed by allowErrors=true\n{named}{clipped}");
    }

    public static string Joined(string counters, string? sites) =>
        sites is null || counters.Length is 0 ? counters : counters + "\n" + sites;

    private static Site[] PerFile(IReadOnlyDictionary<string, int> errors) =>
    [
        .. errors
            .GroupBy(entry => FileOf(entry.Key) ?? NoFile, StringComparer.Ordinal)
            .Select(file => new Site(file.Key, file.Sum(entry => entry.Value), IdsOf(file)))
            .OrderByDescending(site => site.Count)
            .ThenBy(site => site.File, StringComparer.Ordinal),
    ];

    private static string IdsOf(IEnumerable<KeyValuePair<string, int>> errors)
    {
        string[] ids =
        [
            .. errors
                .Where(entry => FileOf(entry.Key) is not null)
                .GroupBy(entry => entry.Key[..entry.Key.IndexOf(' ', StringComparison.Ordinal)], StringComparer.Ordinal)
                .OrderByDescending(id => id.Sum(entry => entry.Value))
                .ThenBy(id => id.Key, StringComparer.Ordinal)
                .Select(id => id.Key),
        ];

        return ids switch
        {
            [] => string.Empty,
            [var only] => " " + only,
            [var first, ..] => string.Create(CultureInfo.InvariantCulture, $" {first}+{ids.Length - 1}"),
        };
    }

    private readonly record struct Site(string File, int Count, string Ids);

    internal static string? FileOf(string key)
    {
        var start = key.IndexOf(' ', StringComparison.Ordinal) + 1;
        var end = key.IndexOf(": ", start, StringComparison.Ordinal);

        return start > 0 && end > start ? key[start..end] : null;
    }

    public static string? Recalled(string? root, string? sites, int count, bool verbose)
    {
        if (root is null)
            return sites;

        var previous = Swapped(root, sites);

        return verbose || sites is null || !string.Equals(previous, sites, StringComparison.Ordinal)
            ? sites
            : string.Create(CultureInfo.InvariantCulture, $"errors in scope: unchanged ({count}{(sites.Contains(Phantom, StringComparison.Ordinal) ? ", " + Phantom : string.Empty)})");
    }

    private const string Phantom = "PHANTOM";

    public static void Forget(string root) => Previous.TryRemove(root, out _);
}
