using System.Collections.Concurrent;
namespace TerseSharp.Core;

internal static class ErrorSites
{
    private const int Shown = 3;

    private const string NoFile = "(no file)";

    public static string? Describe(IReadOnlyDictionary<string, int> errors, int introduced)
    {
        if (errors.Count is 0 || introduced > 0)
            return null;

        var ranked = PerFile(errors).OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).ToArray();
        var shown = string.Join(", ", ranked.Take(Shown).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key} {entry.Value}")));

        return ranked.Length > Shown
            ? string.Create(CultureInfo.InvariantCulture, $"errors in scope: {shown} +{ranked.Length - Shown} more file(s)")
            : "errors in scope: " + shown;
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

    private static Dictionary<string, int> PerFile(IReadOnlyDictionary<string, int> errors)
    {
        var perFile = new Dictionary<string, int>(errors.Count, StringComparer.Ordinal);

        foreach (var (key, count) in errors)
        {
            var file = FileOf(key);
            perFile[file] = perFile.GetValueOrDefault(file) + count;
        }

        return perFile;
    }

    private static string FileOf(string key)
    {
        var rest = key.AsSpan(key.IndexOf(' ', StringComparison.Ordinal) + 1);
        var end = rest.IndexOf(": ", StringComparison.Ordinal);

        return end > 0 ? new string(rest[..end]) : NoFile;
    }

    public static string? Recalled(string? root, string? sites, int count, bool verbose)
    {
        if (root is null)
            return sites;

        var previous = Swapped(root, sites);

        return verbose || sites is null || !string.Equals(previous, sites, StringComparison.Ordinal)
            ? sites
            : string.Create(CultureInfo.InvariantCulture, $"errors in scope: unchanged ({count})");
    }

    public static void Forget(string root) => Previous.TryRemove(root, out _);
}
