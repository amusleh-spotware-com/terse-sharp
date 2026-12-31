using System.Collections.Immutable;
using TerseSharp.Core;

namespace TerseSharp.DashboardTests;

internal sealed class DashboardHome : IAsyncDisposable
{
    private const int DeleteAttempts = 60;

    private static readonly TimeSpan DeletePause = TimeSpan.FromMilliseconds(250);

    public const string FirstSession = "20260101120000-11";
    public const string SecondSession = "20260101130000-22";
    public const string OldSession = "20251220120000-33";
    public const string SecurityText = "Pay  builds SQL from text";
    public const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>";
    public static readonly string SecurityId = PolicyRules.All.Single(static rule => rule.Rule is PolicyRule.SecurityBasics).Id;
    public static readonly string CommentsId = PolicyRules.All.Single(static rule => rule.Rule is PolicyRule.Comments).Id;

    private int written;

    public DashboardHome()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(Shop, ".git"));
        Directory.CreateDirectory(System.IO.Path.Combine(Ledger, ".git"));
    }

    public string Path { get; } = PathBoundary.RealDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "terse-dashboard-tests", Guid.NewGuid().ToString("N")));

    public string Shop => System.IO.Path.Combine(Path, "repos", "shop");

    public string Ledger => System.IO.Path.Combine(Path, "repos", "ledger");

    public DateTimeOffset Now { get; } = TimeProvider.System.GetUtcNow();

    public async ValueTask DisposeAsync()
    {
        for (var attempt = 1; !IsDeleted(lastAttempt: attempt == DeleteAttempts); attempt++)
            await Task.Delay(DeletePause);
    }

    private bool IsDeleted(bool lastAttempt)
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);

            return true;
        }
        catch (Exception exception) when (!lastAttempt && exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public Task EnableAsync() => SettingsFile.WriteAsync(Path, DashboardSettings.Default with { Enabled = true }, TestContext.Current.CancellationToken);

    public Task<DashboardSettings> SettingsAsync() => SettingsFile.ReadAsync(Path, TestContext.Current.CancellationToken);

    public Task ConfigureAsync(string text) => File.WriteAllTextAsync(System.IO.Path.Combine(Shop, ".terse.json"), text, TestContext.Current.CancellationToken);

    public async Task SeedAsync()
    {
        await AppendAsync(Agent("read", "symbols", "old"));
        await AppendAsync(Call(Shop, FirstSession, "read_text", 40, 400, 8) with { CallId = "read", Files = Sources(1, 1_000), Milliseconds = 10, Arguments = "{\"path\":\"src/Pay.cs\"}", Answer = "Pay  class public" });
        await AppendAsync(Call(Shop, FirstSession, "get_symbol_source", 80, 800, 7) with { CallId = "symbols", Files = Sources(5, 400), Milliseconds = 20 });
        await AppendAsync(Call(Shop, FirstSession, "replace_symbol", 400, 200, 6) with { Outcome = "CompileRegression", Milliseconds = 30 });
        await AppendAsync(Call(Shop, FirstSession, "replace_symbol", 400, 200, 5) with { Outcome = "PolicyViolation", Milliseconds = 40, Findings = [new(SecurityId, FindingVerdict.Rejected, 1, "src/Pay.cs:12", SecurityText)] });
        await AppendAsync(Call(Shop, FirstSession, "add_member", 200, 40, 4) with { Milliseconds = 50, Findings = [new(CommentsId, FindingVerdict.Warned, 3, "src/Cart.cs", "3 Cart.Add has a comment")] });
        await AppendAsync(Call(Shop, FirstSession, "search_text", 40, 1_200, 3) with { Milliseconds = 60, RoundTrips = 2 });
        await AppendAsync(Call(Shop, FirstSession, "get_symbol", 40, 120, 2) with { Outcome = "AmbiguousSymbol", Milliseconds = 70 });
        await AppendAsync(Call(Ledger, SecondSession, "build", 40, 100, 1) with { BaselineCharacters = 12_000, Milliseconds = 6_000, RepeatedRunMilliseconds = 186_000, Client = "cursor" });
        await AppendAsync(Call(Shop, OldSession, "read_text", 40, 40, 10 * 24 * 60) with { CallId = "old", Files = Sources(101, 1) });
        await AppendAsync(new BlockEvent(Now.AddMinutes(-9), Shop, "claude", "Grep", "search_text") { Text = "class Pay" });
        await AppendAsync(new BlockEvent(Now.AddMinutes(-3), Ledger, "claude", "Bash", "build") { Text = "dotnet build" });
    }

    public AgentEvent Agent(params string[] calls) => new(Now, AgentEvent.Shared, "conversation") { Calls = [.. calls] };

    public static ImmutableArray<SeenFile> Sources(int count, long tokens) =>
        [.. Enumerable.Range(0, count).Select(index => new SeenFile(string.Create(CultureInfo.InvariantCulture, $"{count}-{index}"), tokens * 4, tokens))];

    public CallEvent Call(string repository, string session, string tool, int input, int output, double minutesAgo) =>
        new(Now.AddMinutes(-minutesAgo), repository, session, tool, "ok")
        {
            Client = "claude-code",
            Version = "1.2.3",
            Milliseconds = 10,
            InputCharacters = input,
            OutputCharacters = output,
            SurfaceTokens = 20_000,
        };

    public Task AppendAsync(UsageEvent entry) =>
        EventLog.AppendAsync(Path, entry, "seed" + Interlocked.Increment(ref written).ToString(CultureInfo.InvariantCulture), TestContext.Current.CancellationToken);
}
