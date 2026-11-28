using System.Text.RegularExpressions;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed partial class RetryTokenE2ETests(TerseServerFixture server)
{
    private static readonly Dictionary<string, Probe> Probes = new(StringComparer.Ordinal)
    {
        ["write_text"] = new(new() { ["files"] = new[] { new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/RetryTokenProbe.cs", ["content"] = "namespace Fixture.Trading;\n\npublic sealed class RetryTokenProbe;\n" } }, ["force"] = true, ["dryRun"] = true }, Lands: true),
        ["edit_text"] = new(new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["oldText"] = "public int Unused()", ["newText"] = "public int Unused(" }, Lands: false),
        ["replace_symbol_body"] = new(new() { ["symbolId"] = "OrderService.Unused", ["body"] = "=> 4242", ["dryRun"] = true }, Lands: true),
        ["replace_symbol"] = new(new() { ["symbolId"] = "OrderService.Unused", ["declaration"] = "public int Unused() => 4242;", ["dryRun"] = true }, Lands: true),
        ["add_member"] = new(new() { ["typeSymbolId"] = "OrderService", ["declaration"] = "public int RetryTokenProbe() => 1;", ["dryRun"] = true }, Lands: true),
    };

    public static TheoryData<string> ProbedTools() => [.. Probes.Keys];

    [Fact]
    public async Task EveryToolThatTakesARetryToken_HasAProbe()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var takers = tools.Where(tool => tool.JsonSchema.GetProperty("properties").TryGetProperty("retryWith", out _)).Select(tool => tool.Name).Order(StringComparer.Ordinal).ToArray();

        Assert.NotEmpty(takers);
        Assert.Equal(Probes.Keys.Order(StringComparer.Ordinal), takers);
    }

    [Theory]
    [MemberData(nameof(ProbedTools))]
    public async Task ATokenMintedOnAColdWorkspace_IsTheLastLineOfTheAnswerAloneOnIt(string tool)
    {
        await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"), ["reload"] = true });

        var answer = await server.CallAsync(tool, Probes[tool].Arguments);

        if (Probes[tool].Lands)
            Assert.Contains("\ncompilations=realized", answer, StringComparison.Ordinal);

        Assert.Matches(TokenLine(), answer.Split('\n')[^1].TrimEnd('\r'));
    }

    [GeneratedRegex(@"^retryWith=r\d+( applies this preview)?$")]
    private static partial Regex TokenLine();

    private sealed record Probe(Dictionary<string, object?> Arguments, bool Lands);
}
