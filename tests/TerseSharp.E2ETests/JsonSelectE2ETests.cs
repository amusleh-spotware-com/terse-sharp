using System.Text;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class JsonSelectE2ETests(TerseServerFixture server)
{
    private const string ReadText = "read_text";
    private const string Select = "select";

    [Fact]
    public async Task ReadText_WithSelect_PrintsOneNodeOfALargeJsonForAFractionOfTheWholeRead()
    {
        var directory = Directory.CreateTempSubdirectory("terse-select-");

        try
        {
            var path = await WrittenAsync(directory, "api.json", 200);

            var whole = await server.CallAsync(ReadText, new() { ["path"] = path });
            var node = await server.CallAsync(ReadText, new() { ["path"] = path, [Select] = "$.paths['/bonds42'].get" });

            Assert.StartsWith("lines 45-45  outside-workspace\n{ \"operationId\": \"op42\" }", node, StringComparison.Ordinal);
            Assert.DoesNotContain("op41", node, StringComparison.Ordinal);
            Assert.InRange(ToolCensus.Tokens(node), 1, ToolCensus.Tokens(whole) / 20);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task ReadText_WithSelectOverPaths_AnswersTheNodeOfEveryFileAndTheKeysWhereItIsMissing()
    {
        var directory = Directory.CreateTempSubdirectory("terse-select-");

        try
        {
            var wide = await WrittenAsync(directory, "wide.json", 3);
            var narrow = await WrittenAsync(directory, "narrow.json", 1);

            var answer = await server.CallAsync(ReadText, new() { ["paths"] = new[] { wide, narrow }, [Select] = "$.paths['/bonds2'].get.operationId" });

            Assert.Contains("lines 5-5  outside-workspace\n\"op2\"", answer, StringComparison.Ordinal);
            Assert.Contains("$.paths is an object with 1 keys: /bonds0", answer, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task ReadText_WithSelectOnACSharpFileOrBesideLines_IsRefusedInsteadOfAnsweringSomethingElse()
    {
        var source = await server.CallAsync(ReadText, new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", [Select] = "$.a" });
        var ranged = await server.CallAsync(ReadText, new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", [Select] = "$.a", ["lines"] = "1-2" });

        Assert.Contains("does not parse as JSON at line 1", source, StringComparison.Ordinal);
        Assert.Contains("'select' names the one JSON node to print", ranged, StringComparison.Ordinal);
    }

    private static async Task<string> WrittenAsync(DirectoryInfo directory, string name, int count)
    {
        var path = Path.Combine(directory.FullName, name);
        var text = new StringBuilder("{\n  \"paths\": {\n");

        for (var index = 0; index < count; index++)
            text.Append(CultureInfo.InvariantCulture, $"    \"/bonds{index}\": {{ \"get\": {{ \"operationId\": \"op{index}\" }} }},\n");

        text.Append("  }\n}\n");
        await File.WriteAllTextAsync(path, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), TestContext.Current.CancellationToken);

        return path;
    }
}
