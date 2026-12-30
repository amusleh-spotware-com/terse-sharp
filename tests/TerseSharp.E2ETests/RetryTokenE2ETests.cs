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

    [Fact]
    public async Task EditText_WithTwentySixCSharpEntriesThatNeedEachOther_LandsThemUnderOneGate()
    {
        const string Probe = "src/Fixture.Trading/BatchCapProbe.cs";
        string[] names = [.. Enumerable.Range(10, 25).Select(static index => "Value" + index.ToString(CultureInfo.InvariantCulture))];
        var members = string.Concat(names.Select(static name => $"    public static int {name} => Old;\n"));

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\ninternal static class BatchCapProbe\n{\n    private const int Old = 1;\n" + members + "}\n", ["force"] = true });

        try
        {
            object[] edits = [.. names.Select(static name => Replaced(name + " => Old;", name + " => Latest;")), Replaced("int Old = 1;", "int Latest = 1;")];
            var landed = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = edits });
            var after = await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), TestContext.Current.CancellationToken);

            Assert.Contains("BatchCapProbe.cs  changedLines=26", landed, StringComparison.Ordinal);
            Assert.DoesNotContain("past the 25th", landed, StringComparison.Ordinal);
            Assert.DoesNotContain("Old", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    private static Dictionary<string, object?> Replaced(string oldText, string newText) => new() { ["oldText"] = oldText, ["newText"] = newText };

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

    [Fact]
    public async Task EditText_WithACorrectionNamingTheSecondHeldFile_LandsTheFirstAsItWasHeld()
    {
        const string First = "terse-held-first.md";
        const string Second = "terse-held-second.md";

        try
        {
            object[] both = [Created(First, "first"), Created(Second, "second")];
            object[] correction = [Created(Second, "corrected")];
            var held = await server.CallAsync("edit_text", new() { ["dryRun"] = true, ["edits"] = both });
            var start = held.LastIndexOf('=') + 1;
            var landed = await server.CallAsync("edit_text", new() { ["retryWith"] = held[start..held.IndexOf(' ', start)], ["edits"] = correction });

            Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
            Assert.Equal(("first", "corrected"), (await OnDiskAsync(First), await OnDiskAsync(Second)));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = First, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Second, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnotherEditOfAHeldFile_NamesTheHeldEditItReplaced()
    {
        const string Probe = "terse-held-replaced.md";
        Dictionary<string, object?> passed = new() { ["path"] = Probe, ["oldText"] = "three", ["newText"] = "THREE" };

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "one\ntwo\nthree\n" });

        try
        {
            object[] both = [Replaced("one", "ONE"), Replaced("two", "TWO")];
            object[] correction = [passed];
            var held = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["dryRun"] = true, ["edits"] = both });
            var start = held.LastIndexOf('=') + 1;
            var landed = await server.CallAsync("edit_text", new() { ["retryWith"] = held[start..held.IndexOf(' ', start)], ["edits"] = correction });

            Assert.Contains("NOTE a passed edit replaced held edit 1 of 'terse-held-replaced.md', which is not applied: 'one'", landed, StringComparison.Ordinal);
            Assert.Equal("one\nTWO\nTHREE", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    private static Dictionary<string, object?> Created(string path, string text) => new() { ["path"] = path, ["newText"] = text };

    private static async Task<string> OnDiskAsync(string path) =>
        (await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, path), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n").TrimEnd();

    [GeneratedRegex(@"^retryWith=r\d+( applies this preview)?$")]
    private static partial Regex TokenLine();

    private sealed record Probe(Dictionary<string, object?> Arguments, bool Lands);
}
