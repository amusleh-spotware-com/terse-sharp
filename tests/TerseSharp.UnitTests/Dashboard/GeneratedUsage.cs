using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

internal sealed class GeneratedUsage(string home)
{
    private const int Seed = 7919;
    private const int Calls = 3_000;
    private const int Blocks = 300;
    private const int Compactions = 60;
    private const int MinutesBack = 45 * 24 * 60;
    private const int Files = 25;
    private const string Succeeded = "ok";

    private static readonly string[] Reads = ["read_text", "get_symbol_source"];
    private static readonly string[] Tools = [.. Reads, .. Reads, "build", "run_tests", "replace_symbol", "add_member", "search_text", "find_usages", "edit_text", "gate"];
    private static readonly string[] Outcomes = [Succeeded, Succeeded, Succeeded, Succeeded, Succeeded, "CompileRegression", "PolicyViolation", "AmbiguousSymbol", "NameTaken", "SymbolNotFound", "Timeout"];
    private static readonly string[] Parts = ["PolicyViolation", "EditConflict", "CompileRegression"];
    private static readonly string[] Repositories = ["/work/shop", "/work/ledger", "/other/shop"];
    private static readonly string[] Rules = ["TERSE112", "TERSE100", "CA2100", "CA5350", "not named"];
    private static readonly string[] Agents = [string.Empty, "helper", "copy"];
    private static readonly SeenFile[] Sources = [.. Enumerable.Range(1, 60).Select(static index => new SeenFile("file" + index.ToString(CultureInfo.InvariantCulture), index * 3_000L, index * 800L))];

    private readonly Random random = new(Seed);

    public static DateTimeOffset Now { get; } = new(2026, 11, 2, 9, 20, 0, TimeSpan.Zero);

    public async Task<IReadOnlyList<string>> WrittenAsync(CancellationToken cancellationToken)
    {
        CallEvent[] calls = [.. Enumerable.Range(0, Calls).Select(Call)];
        UsageEvent[] others = [.. Enumerable.Range(0, Blocks).Select(_ => Block()), .. calls.Where(_ => random.Next(12) > 0).Select(Owner), .. Enumerable.Range(0, Compactions).Select(_ => Agent(At()) with { Compacted = true })];
        string[] lines = [.. calls.Concat(others).Select(Line)];
        var folder = Directory.CreateDirectory(Path.Combine(DashboardFolder.Events(home), "generated"));

        foreach (var (index, part) in lines.Chunk((lines.Length / Files) + 1).Index())
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, $"{index}.jsonl"), string.Concat(part.Select(static line => line + "\n")), cancellationToken);

        return lines;
    }

    private static string Line(UsageEvent entry) => JsonSerializer.Serialize(entry, UsageJson.Default.UsageEvent);

    private T One<T>(T[] values) => values[random.Next(values.Length)];

    private DateTimeOffset At() => Now.AddMinutes(-random.NextDouble() * MinutesBack);

    private BlockEvent Block() => new(At(), One(Repositories), "agent", One(["Bash", "Read", "Grep"]), One(Tools));

    private AgentEvent Agent(DateTimeOffset at) =>
        One(Agents) is var agent ? new(at, AgentEvent.Shared, One(["first", "second"])) { Agent = agent, Forked = agent is "copy" } : throw new InvalidOperationException();

    private AgentEvent Owner(CallEvent call) => Agent(call.At) with { Calls = [call.CallId ?? string.Empty] };

    private CallEvent Call(int index)
    {
        var (sent, answered, isCurrent) = (random.Next(5, 4_000), random.Next(20, 30_000), random.Next(5) > 0);
        var (tool, outcome) = (One(Tools), One(Outcomes));
        var hasFiles = isCurrent && outcome is Succeeded && Reads.Contains(tool);
        long? baseline = !hasFiles && random.Next(2) is 0 ? random.Next(0, 90_000) : null;

        return new(At(), One(Repositories), "server" + random.Next(12).ToString(CultureInfo.InvariantCulture), tool, outcome)
        {
            Client = "c",
            Version = "1",
            Milliseconds = random.Next(0, 90_000),
            InputCharacters = sent,
            OutputCharacters = answered,
            BaselineCharacters = baseline,
            InputTokens = isCurrent ? sent / 3 : null,
            OutputTokens = isCurrent ? answered / 3 : null,
            BaselineTokens = isCurrent && baseline is { } known ? known / 5 : null,
            RepeatedRunMilliseconds = random.Next(10) is 0 ? random.Next(0, 200_000) : null,
            RoundTrips = random.Next(4) is 0 ? random.Next(1, 9) : 0,
            Findings = [.. Enumerable.Range(0, Math.Max(0, random.Next(8) - 5)).Select(_ => Finding())],
            CallId = "call" + index.ToString(CultureInfo.InvariantCulture),
            Files = hasFiles ? Read() : [],
            Partial = random.Next(3) is 0,
            Preview = random.Next(8) is 0,
            RefusedPart = outcome is Succeeded && random.Next(9) is 0 ? One(Parts) : null,
        };
    }

    private ImmutableArray<SeenFile> Read() => [.. random.GetItems(Sources, random.Next(1, 4)).Distinct().Select(file => file with { ReturnedCharacters = random.Next(1, 40_000), ReturnedTokens = random.Next(1, 12_000), Clipped = random.Next(4) is 0 })];

    private RuleFinding Finding() => new(One(Rules), One(Enum.GetValues<FindingVerdict>()), random.Next(1, 4), "src/A.cs:1", "A  x");
}
