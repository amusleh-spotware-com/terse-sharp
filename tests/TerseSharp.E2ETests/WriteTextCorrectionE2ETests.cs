namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class WriteTextCorrectionE2ETests(TerseServerFixture server)
{
    private const string First = "src/Fixture.Trading/CorrectedProbe.cs";
    private const string Second = "src/Fixture.Trading/CorrectedProbeTwo.cs";
    private const string Third = "src/Fixture.Trading/CorrectedProbeThree.cs";
    private const string Note = "terse-corrected-probe.md";

    [Fact]
    public async Task WriteText_ARolledBackBatchRetriedWithFiles_ReplacesTheNamedFileAddsTheNewOneAndReplaysTheRest()
    {
        try
        {
            var rejected = await server.CallAsync("write_text", new()
            {
                ["files"] = new[] { Entry(First, Type("CorrectedProbe", "Missing()")), Entry(Second, Type("CorrectedProbeTwo", "2")) },
            });

            Assert.Contains("ERROR CompileRegression", rejected, StringComparison.Ordinal);

            var landed = await server.CallAsync("write_text", new()
            {
                ["retryWith"] = Token(rejected),
                ["files"] = new[] { Entry(Full(First), Type("CorrectedProbe", "1")), Entry(Third, Type("CorrectedProbeThree", "3")) },
            });

            Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
            Assert.Equal(
                [Type("CorrectedProbe", "1"), Type("CorrectedProbeTwo", "2"), Type("CorrectedProbeThree", "3")],
                [await ReadAsync(First), await ReadAsync(Second), await ReadAsync(Third)]);
        }
        finally
        {
            foreach (var path in new[] { First, Second, Third })
                await server.CallAsync("write_text", new() { ["path"] = path, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_AOneFileTokenRetriedWithFiles_WritesTheCorrectedTextAndRefusesATopLevelPathBesideIt()
    {
        try
        {
            var token = Token(await server.CallAsync("write_text", new() { ["path"] = Note, ["content"] = "held\n", ["dryRun"] = true }));
            var refused = await server.CallAsync("write_text", new() { ["retryWith"] = token, ["path"] = Note, ["files"] = new[] { Entry(Note, "corrected\n") } });

            Assert.StartsWith("ERROR InvalidArgument: files= was passed together with a top-level path", refused, StringComparison.Ordinal);

            var landed = await server.CallAsync("write_text", new() { ["retryWith"] = token, ["files"] = new[] { Entry(Note, "corrected\n") } });

            Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
            Assert.Equal("corrected\n", await ReadAsync(Note));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Note, ["delete"] = true });
        }
    }

    private static Dictionary<string, object?> Entry(string path, string content) => new() { ["path"] = path, ["content"] = content };

    private static string Type(string name, string value) =>
        "namespace Fixture.Trading;\n\npublic sealed class " + name + "\n{\n    public int Value => " + value + ";\n}\n";

    private static string Full(string path) => Path.Combine(TerseServerFixture.FixtureRoot, path);

    private static async Task<string> ReadAsync(string path) =>
        (await File.ReadAllTextAsync(Full(path), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");

    private static string Token(string answer)
    {
        var held = answer.AsSpan(answer.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length);
        var end = held.IndexOfAnyWhiteSpace();

        return (end < 0 ? held : held[..end]).ToString();
    }
}
