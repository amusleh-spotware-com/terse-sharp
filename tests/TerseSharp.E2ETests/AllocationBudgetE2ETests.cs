using System.Text.Json;
using TerseSharp.Server.Reports;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class AllocationBudgetE2ETests : IAsyncLifetime
{
    private const int MinBudgets = 16;
    private const int Rounds = 8;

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
        var steps = await StepsAsync();

        foreach (var step in steps)
            await CallAsync(step);

        var calls = await CallLog.ReadAsync(home, DateTimeOffset.MinValue, TestContext.Current.CancellationToken);
        var least = calls.GroupBy(static call => call.Tool, StringComparer.Ordinal).ToDictionary(static tool => tool.Key, static tool => tool.Min(static call => call.AllocatedKb), StringComparer.Ordinal);
        string[] over = [.. steps.Where(step => least[step.Tool] > step.BudgetKb).Select(step => string.Create(CultureInfo.InvariantCulture, $"{step.Tool} allocated {least[step.Tool]} KB, budget {step.BudgetKb} KB"))];

        Assert.All(steps, step => Assert.True(least[step.Tool] > 0, step.Tool + " measured nothing"));
        Assert.True(over.Length is 0, string.Join('\n', over));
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
