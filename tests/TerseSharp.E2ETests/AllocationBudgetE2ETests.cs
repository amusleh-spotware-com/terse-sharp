using System.Text.Json;
using TerseSharp.Server.Reports;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class AllocationBudgetE2ETests : IAsyncLifetime
{
    private const int MinBudgets = 35;
    private const int Rounds = 8;
    private const int Attempts = 6;
    private const int Loose = 3;
    private const int FreeKb = 32;

    private readonly string home = Directory.CreateTempSubdirectory("terse-e2e-budget-").FullName;

    private TerseServerProcess server = null!;

    private sealed record Step(string Tool, long BudgetKb, IReadOnlyList<Dictionary<string, object?>> Variants);

    public async ValueTask InitializeAsync() => server = await TerseServerProcess.StartAsync(
        TerseServerFixture.FixtureRoot,
        [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx")],
        new Dictionary<string, string>(StringComparer.Ordinal) { ["TERSE_HOME"] = home },
        TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(home);
    }

    [Fact]
    public async Task EveryMostUsedTool_AllocatesNoMoreThanItsBudget()
    {
        List<string> wrong = [];

        await SettledAsync();

        foreach (var step in await StepsAsync())
            wrong.AddRange(Judged(step, await LeastAsync(step)));

        Assert.True(wrong.Count is 0, string.Join('\n', wrong));
    }

    [Fact]
    public async Task TheBudgets_NameAdvertisedToolsOnceAndTheirNumberOnlyGrows()
    {
        string[] budgeted = [.. (await StepsAsync()).Select(static step => step.Tool)];
        var advertised = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(budgeted.Length >= MinBudgets, "a budget was removed");
        Assert.Equal(budgeted.Length, budgeted.Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(budgeted.Except(advertised.Select(static tool => tool.Name), StringComparer.Ordinal));
    }

    private static IEnumerable<string> Judged(Step step, long least)
    {
        if (least > step.BudgetKb)
            yield return string.Create(CultureInfo.InvariantCulture, $"{step.Tool} allocated {least} KB, budget {step.BudgetKb} KB");

        if (step.BudgetKb > (least * Loose) + FreeKb)
            yield return string.Create(CultureInfo.InvariantCulture, $"{step.Tool} allocated {least} KB, so its budget of {step.BudgetKb} KB would miss a regression; lower it");
    }

    private async Task SettledAsync()
    {
        await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx") }, TestContext.Current.CancellationToken);
        await server.CallAsync("get_diagnostics", [], TestContext.Current.CancellationToken);
    }

    private async Task<long> LeastAsync(Step step)
    {
        var least = long.MaxValue;

        for (var attempt = 0; attempt < Attempts && least > step.BudgetKb; attempt++)
        {
            await CallAsync(step);

            var calls = await CallLog.ReadAsync(home, DateTimeOffset.MinValue, TestContext.Current.CancellationToken);

            least = calls.Where(call => string.Equals(call.Tool, step.Tool, StringComparison.Ordinal)).Min(static call => call.AllocatedKb);
        }

        return least;
    }

    private async Task CallAsync(Step step)
    {
        for (var round = 0; round < Rounds; round++)
        {
            var answer = await server.CallAsync(step.Tool, step.Variants[0], TestContext.Current.CancellationToken);

            Assert.False(answer.StartsWith("ERROR", StringComparison.Ordinal), step.Tool + ": " + answer);
        }
    }

    private static async Task<IReadOnlyList<Step>> StepsAsync()
    {
        await using var file = File.OpenRead(Path.Combine(TerseServerFixture.RepositoryRoot, "benchmarks", "budgets.json"));

        return await JsonSerializer.DeserializeAsync<List<Step>>(file, JsonSerializerOptions.Web, TestContext.Current.CancellationToken) ?? [];
    }
}
