using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class CallBatchTests
{
    [Fact]
    public void Parsed_ForCallsOfSeveralTools_KeepsTheOrderTheToolsAndTheirArguments()
    {
        var calls = CallBatch.Parsed("[{\"tool\": \"read_text\", \"arguments\": {\"path\": \"README.md\"}}, {\"tool\": \"changed_files\"}]").Value!;

        Assert.Equal(["read_text", "changed_files"], calls.Select(call => call.Tool));
        Assert.Equal("README.md", calls[0].Arguments["path"]!.GetValue<string>());
        Assert.Empty(calls[1].Arguments);
    }

    [Theory]
    [InlineData(null, "is not a JSON array")]
    [InlineData("{\"tool\": \"read_text\"}", "is not a JSON array")]
    [InlineData("[", "--json did not parse")]
    [InlineData("[]", "a batch takes 1 to 25 calls, not 0")]
    [InlineData("[7]", "call 1 is not a JSON object")]
    [InlineData("[{\"tool\": \"read_text\"}, {\"arguments\": {}}]", "call 2 names no tool")]
    [InlineData("[{\"tool\": \"read_text\", \"path\": \"README.md\"}]", "call 1 carries 'path' beside tool and arguments")]
    [InlineData("[{\"tool\": \"read_text\", \"arguments\": []}]", "call 1 has arguments that are not a JSON object")]
    public void Parsed_ForABatchItCannotRun_NamesTheCallAndWhatIsWrong(string? json, string problem)
    {
        var refusal = CallBatch.Parsed(json).Error!.Render();

        Assert.Contains(problem, refusal, StringComparison.Ordinal);
        Assert.Contains("remedy: pass --json '[{\"tool\"", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void Parsed_ForMoreCallsThanTheLimit_RefusesTheWholeBatch() =>
        Assert.Contains(
            "not 26",
            CallBatch.Parsed("[" + string.Join(',', Enumerable.Repeat("{\"tool\": \"changed_files\"}", CallBatch.MaxCalls + 1)) + "]").Error!.Render(),
            StringComparison.Ordinal);
}
