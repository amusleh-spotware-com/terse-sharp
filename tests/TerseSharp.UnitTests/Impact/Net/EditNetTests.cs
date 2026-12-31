namespace TerseSharp.UnitTests.Impact.Net;

public sealed class EditNetTests(ITestOutputHelper output)
{
    private const string Seeds = "TERSE_EDIT_NET_SEEDS";
    private const int Edits = 100;

    [Fact]
    public async Task TheSolution_StartsWithoutAnError()
    {
        using var run = new NetRun(seed: 0, TestContext.Current.CancellationToken);

        var found = await NetTruth.OfAsync(run.Begin().Projects, TestContext.Current.CancellationToken);

        Assert.Empty(found.Errors);
    }

    [Fact]
    public async Task EveryShape_ThereAndBack_IsJudgedAsAFullCompileJudgesIt()
    {
        using var run = new NetRun(seed: 0, TestContext.Current.CancellationToken);

        await run.ShapesAsync(run.Begin());

        Assert.True(run.Mismatches.Count is 0, string.Join('\n', run.Mismatches));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(337)]
    [InlineData(437)]
    public async Task ChainsOfEdits_AreJudgedAsAFullCompileJudgesThem(int seed)
    {
        using var run = new NetRun(seed, TestContext.Current.CancellationToken);

        await run.ChainsAsync(Edits);

        Assert.True(run.Mismatches.Count is 0, string.Join('\n', run.Mismatches));
        Assert.True(run.Scopes.GetValueOrDefault("named, own in part") + run.Scopes.GetValueOrDefault("project, own in part") > Edits / 10, string.Join(", ", run.Scopes));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(178)]
    public async Task ChainsOfEditsAcrossProjects_AreJudgedAsAFullCompileJudgesThem(int seed)
    {
        using var run = new NetRun(seed, TestContext.Current.CancellationToken, isJoined: true);

        await run.ChainsAsync(Edits);

        output.WriteLine(string.Join(", ", run.Scopes));
        Assert.True(run.Mismatches.Count is 0, string.Join('\n', run.Mismatches));
        Assert.True(run.Scopes.Where(static scope => scope.Key.EndsWith("own in part, joined", StringComparison.Ordinal)).Sum(static scope => scope.Value) > Edits / 20, string.Join(", ", run.Scopes));
    }

    [Fact]
    public async Task TheSeedsAskedFor_FindNoMismatch()
    {
        if ((Environment.GetEnvironmentVariable(Seeds) ?? "5-5").Split('-') is not [var first, var last])
            throw new InvalidOperationException(Seeds + " is two numbers, as 100-200");

        List<string> mismatches = [];

        for (var seed = int.Parse(first, System.Globalization.CultureInfo.InvariantCulture); seed <= int.Parse(last, System.Globalization.CultureInfo.InvariantCulture); seed++)
        {
            using var run = new NetRun(seed, TestContext.Current.CancellationToken, isJoined: seed % 2 is 0);

            await run.ChainsAsync(Edits);
            output.WriteLine($"seed {seed}: {string.Join(", ", run.Scopes)}");
            mismatches.AddRange(run.Mismatches);
        }

        Assert.True(mismatches.Count is 0, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{mismatches.Count} mismatches\n{string.Join('\n', mismatches.Take(40))}"));
    }
}
