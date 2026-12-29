namespace TerseSharp.Core;

internal static class PolicyNotice
{
    private const int MaxNear = 3;

    private const int SharedStart = 3;

    private static readonly string[] Known =
    [
        .. PolicyKeys.Order()
            .Concat(PolicyGroups.All.Select(static info => info.Key))
            .Concat(PolicyRules.All.SelectMany(static info => info.Settings.Prepend(info.Key)))
            .Concat(NamingDefaults.Expressions.Keys.Select(NamingDefaults.Name))
            .Append("limit")
            .Distinct(StringComparer.Ordinal),
    ];

    public static string? Due(PolicyOptions options)
    {
        var text = "terse: policy ignored " + string.Join(", ", options.Ignored.Select(Hinted)) + " - workspace_status lists every known key";

        return PrintedOnce.IsDue(string.Create(CultureInfo.InvariantCulture, $"{options.Revision}|{text}"), text) ? text : null;
    }

    public static string Catalogue(PolicyOptions options) =>
        $"terse: policy ignored {string.Join(", ", options.Ignored)} - policy keys are {string.Join(", ", PolicyKeys.Order())}, groups are {PolicyGroups.Keys()}, rules are {PolicyRules.Keys()}, naming kinds are {NamingDefaults.Keys()}";

    private static string Hinted(string entry) => entry + Hint(entry[(entry.AsSpan().LastIndexOfAny('.', ' ') + 1)..]);

    private static string Hint(string name) => Known.Contains(name, StringComparer.Ordinal)
        ? " (a known key - check its value and its place)"
        : Suggestion(Near(name));

    private static string Suggestion(string[] near) => near is [] ? string.Empty : " (nearest: " + string.Join(", ", near) + ")";

    private static string[] Near(string name) => name.Length < SharedStart || !name.All(char.IsAsciiLetter)
        ? []
        :
        [
            .. Known
                .Where(known => Shared(known, name) >= SharedStart || known.Contains(name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(known => Shared(known, name))
                .ThenBy(static known => known, StringComparer.Ordinal)
                .Take(MaxNear),
        ];

    private static int Shared(string known, string name) => known.AsSpan().CommonPrefixLength(name);
}
