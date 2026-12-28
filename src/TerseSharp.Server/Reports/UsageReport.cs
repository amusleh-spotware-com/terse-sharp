using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text;

namespace TerseSharp.Server.Reports;

internal static class UsageReport
{
    private const int MaxRows = 25;
    private const int MaxGroups = 15;
    private const int MaxPlaces = 5;
    private const long SlowMilliseconds = 60_000;

    private static readonly FrozenSet<string> Faults = FrozenSet.ToFrozenSet(
        [nameof(TerseErrorCode.Internal), nameof(TerseErrorCode.Timeout), nameof(TerseErrorCode.Transient), nameof(TerseErrorCode.Incomplete)],
        StringComparer.Ordinal);

    public static string Product => string.Create(CultureInfo.InvariantCulture, $"TerseSharp {UpdateSettings.Version()} on {RuntimeInformation.RuntimeIdentifier}");

    public static string Summary(Usage usage)
    {
        var text = new StringBuilder();

        text.Append(CultureInfo.InvariantCulture, $"# TerseSharp usage report\n\n- {Product}\n- {usage.Days} day(s) up to {usage.Until.UtcDateTime:yyyy-MM-dd}\n- {usage.Sessions} session file(s), {usage.TotalCalls} TerseSharp call(s)\n");

        if (usage.Unreadable > 0)
            text.Append(CultureInfo.InvariantCulture, $"- {usage.Unreadable} session line(s) could not be read\n");

        Table(text, "Errors the tools answered", "| Tool | Error | Count | Share of its calls | A built-in tool came next |\n|---|---|---:|---:|---:|", Refusals(usage));
        Table(text, "Moments worth a look", "| What happened | Last tool | Count |\n|---|---|---:|", Moments(usage));
        Table(text, "Measured by the server", "| Tool | Version | Calls | Errors | Over 60 s | Longest |\n|---|---|---:|---:|---:|---:|", Measured(usage.Logged));

        return text.ToString();
    }

    public static string Evidence(Usage usage)
    {
        var text = new StringBuilder("# Evidence - PRIVATE\n\nThis file points into your own sessions. Never paste it, or anything it points to, into an issue.\n");

        foreach (var kind in usage.Sightings.GroupBy(sighting => sighting.Finding).GroupBy(group => Rank(group.Key)).OrderBy(kind => kind.Key))
        {
            var groups = kind.OrderByDescending(group => group.Count()).ToArray();

            foreach (var group in groups.Take(MaxGroups))
                Places(text, group.Key, [.. group]);

            if (groups.Length > MaxGroups)
                text.Append(CultureInfo.InvariantCulture, $"\n{groups.Length - MaxGroups} more group(s) like the ones above are not shown.\n");
        }

        return text.ToString();
    }

    private static void Places(StringBuilder text, Finding finding, IReadOnlyCollection<Sighting> sightings)
    {
        text.Append(CultureInfo.InvariantCulture, $"\n## {Described(finding.Signal)}: {string.Join(' ', finding.Tool, finding.Error).TrimEnd()} x{sightings.Count}\n\n");

        foreach (var sighting in sightings.OrderByDescending(sighting => sighting.At).Take(MaxPlaces))
            text.Append(CultureInfo.InvariantCulture, $"- {sighting.Path}:{sighting.Line}  {sighting.At.UtcDateTime:yyyy-MM-dd HH:mm}Z\n");
    }

    private static int Rank(Finding finding) => finding.Signal switch
    {
        Signal.Corrected => 0,
        Signal.Doubted => 1,
        Signal.Undone => 2,
        Signal.Refused when Faults.Contains(finding.Error) => 3,
        Signal.Fallback => 4,
        _ => 5,
    };

    private static void Table(StringBuilder text, string title, string header, string[] rows)
    {
        text.Append(CultureInfo.InvariantCulture, $"\n## {title}\n\n");

        if (rows.Length is 0)
        {
            text.Append("None.\n");
            return;
        }

        text.Append(header).Append('\n').AppendJoin('\n', rows.Take(MaxRows)).Append('\n');

        if (rows.Length > MaxRows)
            text.Append(CultureInfo.InvariantCulture, $"\n{rows.Length - MaxRows} more row(s) not shown.\n");
    }

    private static string[] Refusals(Usage usage)
    {
        var fallbacks = usage.Sightings
            .Where(sighting => sighting.Finding.Signal is Signal.Fallback)
            .CountBy(sighting => sighting.Finding with { Signal = Signal.Refused })
            .ToDictionary();

        return
        [
            .. usage.Sightings
                .Where(sighting => sighting.Finding.Signal is Signal.Refused)
                .CountBy(sighting => sighting.Finding)
                .OrderBy(row => Rank(row.Key))
                .ThenByDescending(row => row.Value)
                .ThenBy(row => row.Key.Tool, StringComparer.Ordinal)
                .Select(row => string.Create(
                    CultureInfo.InvariantCulture,
                    $"| `{row.Key.Tool}` | {row.Key.Error} | {row.Value} | {100.0 * row.Value / usage.Calls[row.Key.Tool]:0.0}% | {fallbacks.GetValueOrDefault(row.Key)} |")),
        ];
    }

    private static string[] Moments(Usage usage) =>
    [
        .. usage.Sightings
            .Where(sighting => sighting.Finding.Signal is Signal.Corrected or Signal.Doubted or Signal.Undone)
            .CountBy(sighting => sighting.Finding)
            .OrderBy(row => row.Key.Signal)
            .ThenByDescending(row => row.Value)
            .Select(row => string.Create(CultureInfo.InvariantCulture, $"| {Described(row.Key.Signal)} | `{row.Key.Tool}` | {row.Value} |")),
    ];

    private static string[] Measured(IReadOnlyList<LoggedCall> logged) =>
    [
        .. logged
            .GroupBy(call => (Tool: CallOutcome.Tool(call.Tool), Version: ReleaseVersion.TryParse(call.Version, out _) ? call.Version : "development"))
            .Select(group => (group.Key, Calls: group.Count(), Errors: group.Count(call => call.Outcome is not CallOutcome.Succeeded), Slow: group.Count(call => call.Milliseconds > SlowMilliseconds), Longest: group.Max(call => call.Milliseconds)))
            .Where(row => row.Errors + row.Slow > 0)
            .OrderByDescending(row => row.Errors + row.Slow)
            .Select(row => string.Create(CultureInfo.InvariantCulture, $"| `{row.Key.Tool}` | {row.Key.Version} | {row.Calls} | {row.Errors} | {row.Slow} | {row.Longest / 1000.0:0.0} s |")),
    ];

    private static string Described(Signal signal) => signal switch
    {
        Signal.Corrected => "You said the tool was wrong",
        Signal.Doubted => "The agent said the tool was wrong",
        Signal.Undone => "The edit was undone",
        Signal.Fallback => "A built-in tool replaced it after an error",
        Signal.Refused => "The tool answered an error",
        _ => throw new ArgumentOutOfRangeException(nameof(signal), signal, null),
    };
}
