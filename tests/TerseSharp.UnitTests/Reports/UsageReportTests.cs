using TerseSharp.Server;
using TerseSharp.Server.Reports;
using static TerseSharp.UnitTests.Reports.SessionLines;

namespace TerseSharp.UnitTests.Reports;

public sealed class UsageReportTests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-report-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(home))
            Directory.Delete(home, recursive: true);
    }

    [Fact]
    public async Task Summary_HoldsCountsAndNothingFromTheSession_WhileEvidencePointsIntoIt()
    {
        var path = await WriteAsync(
            Path.Combine(home, "projects"),
            "one",
            Call("a", Terse("find_usages")),
            Answer("a", "ERROR SymbolNotFound: no symbol 'SecretPayment' in C:/work/SecretApp/Pay.cs"),
            Call("b", "Grep"),
            Call("c", Terse("find_usages")),
            Agent("terse missed SecretPayment, which is wrong"));

        var usage = await UsageScan.RunAsync(home, [Path.Combine(home, "projects")], 7, Now, TestContext.Current.CancellationToken);
        var summary = UsageReport.Summary(usage);
        var evidence = UsageReport.Evidence(usage);

        Assert.Contains("| `find_usages` | SymbolNotFound | 1 | 50.0% | 1 |", summary, StringComparison.Ordinal);
        Assert.Contains("| The agent said the tool was wrong | `find_usages` | 1 |", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("work", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("- " + path + ":1  2026-12-28 11:00Z", evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretPayment", evidence, StringComparison.Ordinal);
    }

    [Fact]
    public void Evidence_OfManyFallbacksAndOneCrash_StillNamesTheCrashAndCountsWhatItLeavesOut()
    {
        var tools = ToolGroups.Tools.Order(StringComparer.Ordinal).Take(60).ToArray();
        Sighting[] sightings =
        [
            .. tools.SelectMany(tool => Enumerable.Repeat(new Sighting(new(Signal.Fallback, tool, "DocumentNotFound"), "s.jsonl", 1, Now), 2)),
            .. tools.SelectMany(tool => Enumerable.Repeat(new Sighting(new(Signal.Refused, tool, "DocumentNotFound"), "s.jsonl", 1, Now), 2)),
            new(new(Signal.Refused, "search_regex", "Internal"), "crash.jsonl", 42, Now),
        ];
        var usage = new Usage(7, Now, 1, ToolGroups.Tools.ToDictionary(tool => tool, _ => 2), sightings, [], 0, []);
        var evidence = UsageReport.Evidence(usage);
        var summary = UsageReport.Summary(usage);

        Assert.Contains("## The tool answered an error: search_regex Internal x1\n\n- crash.jsonl:42", evidence, StringComparison.Ordinal);
        Assert.Equal(2, evidence.Split("45 more group(s) like the ones above are not shown.").Length - 1);
        Assert.Contains("|---:|\n| `search_regex` | Internal | 1 |", summary, StringComparison.Ordinal);
        Assert.Contains("36 more row(s) not shown.", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_OfTheServersOwnLog_ListsOnlyToolsWithErrorsOrSlowCallsAndNeverRawText()
    {
        LoggedCall[] logged =
        [
            new(Now, "1.2.3", "build", "ok", 61_500),
            new(Now, "1.2.3", "build", "Timeout", 10),
            new(Now, "1.2.3", "read_text", "ok", 10),
            new(Now, "C:/Users/ann", "rm -rf", "boom", 10),
        ];

        var summary = UsageReport.Summary(new(7, Now, 0, new Dictionary<string, int>(), [], [], 0, logged));

        Assert.Contains("| `build` | 1.2.3 | 2 | 1 | 1 | 61.5 s |", summary, StringComparison.Ordinal);
        Assert.Contains("| `unknown` | development | 1 | 1 | 0 | 0.0 s |", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("read_text", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("ann", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("boom", summary, StringComparison.Ordinal);
    }
}
