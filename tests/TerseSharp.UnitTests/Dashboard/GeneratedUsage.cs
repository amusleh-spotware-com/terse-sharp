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
    private const int MinutesBack = 45 * 24 * 60;
    private const int Files = 25;

    private static readonly string[] Tools = ["read_text", "get_symbol_source", "build", "run_tests", "replace_symbol", "add_member", "search_text", "find_usages", "edit_text", "gate"];
    private static readonly string[] Outcomes = ["ok", "ok", "ok", "ok", "ok", "CompileRegression", "PolicyViolation", "AmbiguousSymbol", "NameTaken", "SymbolNotFound", "Timeout"];
    private static readonly string[] Repositories = ["/work/shop", "/work/ledger", "/other/shop"];
    private static readonly string[] Rules = ["TERSE112", "TERSE100", "CA2100", "CA5350", "not named"];

    private readonly Random random = new(Seed);

    public static DateTimeOffset Now { get; } = new(2026, 11, 2, 9, 20, 0, TimeSpan.Zero);

    public async Task<IReadOnlyList<string>> WrittenAsync(CancellationToken cancellationToken)
    {
        string[] lines = [.. Enumerable.Range(0, Calls).Select(_ => Line(Call())), .. Enumerable.Range(0, Blocks).Select(_ => Line(Block()))];
        var folder = Directory.CreateDirectory(Path.Combine(DashboardFolder.Events(home), "generated"));

        foreach (var (index, part) in lines.Chunk((lines.Length / Files) + 1).Index())
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, $"{index}.jsonl"), string.Concat(part.Select(static line => line + "\n")), cancellationToken);

        return lines;
    }

    private static string Line(UsageEvent entry) => JsonSerializer.Serialize(entry, UsageJson.Default.UsageEvent);

    private T One<T>(T[] values) => values[random.Next(values.Length)];

    private DateTimeOffset At() => Now.AddMinutes(-random.NextDouble() * MinutesBack);

    private BlockEvent Block() => new(At(), One(Repositories), "agent", One(["Bash", "Read", "Grep"]), One(Tools));

    private CallEvent Call()
    {
        var (sent, answered, isCurrent) = (random.Next(5, 4_000), random.Next(20, 30_000), random.Next(5) > 0);
        long? baseline = random.Next(2) is 0 ? random.Next(0, 90_000) : null;

        return new(At(), One(Repositories), "server" + random.Next(12).ToString(CultureInfo.InvariantCulture), One(Tools), One(Outcomes))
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
        };
    }

    private RuleFinding Finding() => new(One(Rules), One(Enum.GetValues<FindingVerdict>()), random.Next(1, 4), "src/A.cs:1", "A  x");
}
