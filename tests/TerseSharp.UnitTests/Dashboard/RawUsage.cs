using System.Text.Json;

namespace TerseSharp.UnitTests.Dashboard;

internal sealed class RawUsage(IReadOnlyList<string> lines)
{
    private const string Security = "CA";

    private static readonly string[] UnsafeCalls = ["AmbiguousSymbol", "AmbiguousWorkspace", "AmbiguousProject", "EditConflict", "OutOfWorkspace", "ReadOnly", "NameTaken"];

    private readonly JsonElement[] events = [.. lines.Select(static line => JsonElement.Parse(line))];

    public JsonElement[] Calls => Kind("call");

    public JsonElement[] Blocks => Kind("block");

    public RawUsage Where(Func<JsonElement, bool> wanted) => new([.. events.Where(wanted).Select(static entry => entry.GetRawText())]);

    public RawUsage Within(DateTimeOffset from, DateTimeOffset to) => Where(entry => entry.GetProperty("at").GetDateTimeOffset() is var at && at >= from && at <= to);

    public int Errors => Calls.Count(static call => !Is(call, "outcome", "ok"));

    public long Input => Calls.Sum(static call => Tokens(call, "input") ?? 0);

    public long Output => Calls.Sum(static call => Tokens(call, "output") ?? 0);

    public long Baseline => Calls.Sum(static call => Tokens(call, "baseline") ?? 0);

    public long Measured => Calls.Where(static call => Tokens(call, "baseline") is not null).Sum(static call => Tokens(call, "output") ?? 0);

    public int MeasuredCalls => Calls.Count(static call => Tokens(call, "baseline") is not null);

    public int Sessions => Calls.Select(static call => Text(call, "session")).Distinct().Count();

    public int Repositories => events.Select(static entry => Text(entry, "repository")).Distinct().Count();

    public int Unattributed => Calls.Count(static call => call.TryGetProperty("unattributed", out var isUnknown) && isUnknown.GetBoolean());

    public int Broken => Calls.Count(static call => IsStoppedBy(call, "CompileRegression"));

    public int RejectedEdits => Calls.Count(static call => IsStoppedBy(call, "PolicyViolation"));

    public int Unsafe => Calls.Count(static call => Array.Exists(UnsafeCalls, code => IsStoppedBy(call, code)));

    public int Warnings => Findings.Where(static finding => Is(finding, "verdict", "Warned")).Sum(Count);

    public int SecurityFindings => Findings.Where(static finding => Text(finding, "id").StartsWith(Security, StringComparison.Ordinal) && !Is(finding, "verdict", "Overridden")).Sum(Count);

    public int AllFindings => Findings.Sum(Count);

    public int Runs => Calls.Count(static call => call.TryGetProperty("repeatedRunMilliseconds", out _));

    public long RunMilliseconds => Calls.Sum(static call => call.TryGetProperty("repeatedRunMilliseconds", out var took) ? took.GetInt64() - call.GetProperty("milliseconds").GetInt64() : 0);

    public int RoundTrips => Calls.Sum(static call => call.GetProperty("roundTrips").GetInt32());

    private IEnumerable<JsonElement> Findings => Calls.SelectMany(static call => call.GetProperty("findings").EnumerateArray());

    public long Within(double share)
    {
        long[] times = [.. Calls.Select(static call => call.GetProperty("milliseconds").GetInt64())];

        return times.Where(time => times.Count(other => other <= time) >= share * times.Length).DefaultIfEmpty().Min();
    }

    public static string Text(JsonElement entry, string name) => entry.GetProperty(name).GetString() ?? string.Empty;

    private static string? Refusal(JsonElement call) => Is(call, "outcome", "ok") ? RefusedPart(call) : Text(call, "outcome");

    private static string? RefusedPart(JsonElement call) => call.TryGetProperty("refusedPart", out var part) ? part.GetString() : null;

    private static bool IsStoppedBy(JsonElement call, string code) => string.Equals(Refusal(call), code, StringComparison.Ordinal) && !call.TryGetProperty("preview", out _);

    private static bool Is(JsonElement entry, string name, string value) => string.Equals(Text(entry, name), value, StringComparison.Ordinal);

    private static int Count(JsonElement finding) => finding.GetProperty("count").GetInt32();

    private static long? Tokens(JsonElement call, string side) => (call.TryGetProperty(side + "Tokens", out var tokens), call.TryGetProperty(side + "Characters", out var characters)) switch
    {
        (true, _) => tokens.GetInt64(),
        (_, true) => (long)Math.Ceiling(characters.GetInt64() / 4.0),
        _ => null,
    };

    private JsonElement[] Kind(string kind) => [.. events.Where(entry => Is(entry, "kind", kind))];
}
