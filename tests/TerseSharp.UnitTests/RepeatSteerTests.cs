using TerseSharp.Server;

namespace TerseSharp.UnitTests;

[Collection(nameof(RepeatSteerCollection))]
public sealed class RepeatSteerTests
{
    [Fact]
    public void Steer_SaysNothingUntilTheSecondCallOfTheSameTool_AndNothingAgainAfterIt()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.Equal("2 read_text calls in a row - pass paths=[...] with the next 2+ in ONE call", RepeatSteer.Steer("read_text"));
        Assert.Null(RepeatSteer.Steer("read_text"));
    }

    [Fact]
    public void Steer_ForARunFarLongerThanTheThreshold_SteersOnceRatherThanOnEveryCall()
    {
        RepeatSteer.Forget();

        var steered = 0;

        for (var call = 0; call < 8; call++)
        {
            if (RepeatSteer.Steer("read_text") is not null)
                steered++;
        }

        Assert.Equal(1, steered);
    }

    [Fact]
    public void Steer_ResetsOnADifferentTool()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
        Assert.Null(RepeatSteer.Steer("build"));
        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
    }

    [Fact]
    public void Steer_SaysNothingForAToolThatDeclaresNoPluralParameter()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("clean"));
        Assert.Null(RepeatSteer.Steer("clean"));
        Assert.Null(RepeatSteer.Steer("clean"));
        Assert.Null(RepeatSteer.Steer("clean"));
    }

    [Theory]
    [InlineData("get_symbol_source", "symbolIds")]
    [InlineData("search_text", "queries")]
    [InlineData("run_tests", "projects")]
    [InlineData("write_text", "files")]
    [InlineData("edit_text", "edits")]
    [InlineData("resx_set", "files")]
    public void Steer_NamesThePluralParameterOfTheToolItRepeated(string tool, string plural)
    {
        RepeatSteer.Forget();

        RepeatSteer.Steer(tool);

        Assert.Contains(plural + "=[...]", RepeatSteer.Steer(tool)!, StringComparison.Ordinal);
    }

    [Fact]
    public void Steer_SaysNothingToAnAgentThatIsAlreadyBatching_AndForgetsTheRunItComplied()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
        Assert.Null(RepeatSteer.Steer("read_text", batched: true));
        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
    }

    [Fact]
    public void Steer_ForARunOfResourceWrites_NamesTheCrossFileBatchRatherThanTheSameFileOne()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("resx_set"));

        var steer = RepeatSteer.Steer("resx_set");

        Assert.Contains("pass files=[...]", steer, StringComparison.Ordinal);
        Assert.Contains("{path, entries}", steer, StringComparison.Ordinal);
        Assert.DoesNotContain("entries=[...]", steer, StringComparison.Ordinal);
    }

    [Fact]
    public void Steer_ForARangedRead_SaysNothingAndBreaksTheRun()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
        Assert.Null(RepeatSteer.Steer("read_text", batched: false, unbatchable: true));
        Assert.Null(RepeatSteer.Steer("read_text"));
        Assert.NotNull(RepeatSteer.Steer("read_text"));
    }

    [Fact]
    public void Steer_ForASequenceOfRangedReads_NeverOffersABatchThatCannotAnswerThem()
    {
        RepeatSteer.Forget();

        for (var call = 0; call < 5; call++)
            Assert.Null(RepeatSteer.Steer("read_text", batched: false, unbatchable: true));
    }

    [Theory]
    [InlineData("startLine", true)]
    [InlineData("endLine", true)]
    [InlineData("tail", true)]
    [InlineData("section", true)]
    [InlineData("maxLines", false)]
    [InlineData("verbose", false)]
    [InlineData("bytes", false)]
    public void Unbatchable_IsExactlyTheReadArgumentsPathsCannotExpressPerEntry(string argument, bool expected)
    {
        var parameters = new ModelContextProtocol.Protocol.CallToolRequestParams
        {
            Name = "read_text",
            Arguments = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
            {
                ["path"] = System.Text.Json.JsonElement.Parse("\"a.md\""),
                [argument] = System.Text.Json.JsonElement.Parse("1"),
            },
        };

        Assert.Equal(expected, RepeatSteer.Unbatchable(parameters, "read_text"));
        Assert.False(RepeatSteer.Unbatchable(parameters, "get_file_outline"));
    }

    [Fact]
    public void Steer_WhenEveryCallOfTheRunCarriedItsSingularArgument_NamesTheConcreteBatchInsteadOfAPlaceholder()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs"));

        Assert.Equal(
            "2 read_text calls in a row - these are ONE call: paths=[\"src/A.cs\", \"src/B.cs\"]",
            RepeatSteer.Steer("read_text", value: "src/B.cs"));
    }

    [Fact]
    public void Steer_WhenACallOfTheRunCarriedNoSingularArgument_FallsBackToThePlaceholder()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs"));

        Assert.Equal(
            "2 read_text calls in a row - pass paths=[...] with the next 2+ in ONE call",
            RepeatSteer.Steer("read_text"));
    }

    [Fact]
    public void Steer_ForAnArgumentLongerThanTheCap_FallsBackToThePlaceholderRatherThanEchoingIt()
    {
        RepeatSteer.Forget();

        var oversized = new string('x', 200);

        Assert.Null(RepeatSteer.Steer("search_text", value: oversized));

        var steer = RepeatSteer.Steer("search_text", value: oversized);

        Assert.Equal("2 search_text calls in a row - pass queries=[...] with the next 2+ in ONE call", steer);
        Assert.DoesNotContain(oversized, steer, StringComparison.Ordinal);
    }

    [Fact]
    public void Singular_NamesNoToolWhoseSingularArgumentIsAPayloadRatherThanAnIdentifier()
    {
        string[] payloadCarrying = ["add_member", "write_text", "edit_text", "resx_set"];

        Assert.All(payloadCarrying, tool =>
        {
            Assert.Contains(tool, RepeatSteer.Plural.Keys, StringComparer.Ordinal);
            Assert.DoesNotContain(tool, RepeatSteer.Singular.Keys, StringComparer.Ordinal);
        });

        Assert.All(RepeatSteer.Singular.Keys, tool => Assert.Contains(tool, RepeatSteer.Plural.Keys, StringComparer.Ordinal));
    }

    [Fact]
    public void Steer_WhenTheRunKeepsAskingForTheSameTarget_FallsBackRatherThanOfferingARepeatedBatch()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs"));

        var steer = RepeatSteer.Steer("read_text", value: "src/A.cs");

        Assert.Equal("2 read_text calls in a row - pass paths=[...] with the next 2+ in ONE call", steer);
        Assert.DoesNotContain("\"src/A.cs\", \"src/A.cs\"", steer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("edit_text", "edits=[...]", "{path, oldText, newText}")]
    [InlineData("write_text", "files=[...]", "{path, content}")]
    public void Steer_ForAToolWhoseEntriesAreObjects_NamesThePerEntryShapeAndItsOwnPath(string tool, string plural, string shape)
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer(tool));

        var note = RepeatSteer.Steer(tool);

        Assert.NotNull(note);
        Assert.Contains(plural, note, StringComparison.Ordinal);
        Assert.Contains(shape, note, StringComparison.Ordinal);
        Assert.Contains("OWN path", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Steer_ForARunOfResourceWrites_NamesTheTenFileCapSoALongRunIsCostedBeforeItStarts()
    {
        RepeatSteer.Forget();
        RepeatSteer.Steer("resx_set");

        var steer = RepeatSteer.Steer("resx_set");

        Assert.Contains("10 files per call", steer, StringComparison.Ordinal);
        Assert.Contains("46 cultures is 5 calls", steer, StringComparison.Ordinal);
    }

    [Fact]
    public void Steer_ForACallWhoseArgumentThePreviousAnswerNamed_SaysNothingBecauseTheTwoCouldNotHaveBeenOneCall()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "docs/index.md"));
        RepeatSteer.Answered("see docs/guide.md for the rest");

        Assert.Null(RepeatSteer.Steer("read_text", value: "docs/guide.md"));
    }

    [Fact]
    public void Steer_ForARetryOfACallThatTimedOut_SaysNothingBecauseTheRetryExistsOnlyBecauseTheFirstFailed()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("run_tests", value: "Slow.Tests"));
        RepeatSteer.Answered("run_tests Slow.Tests\nFAILED timed out after 600305 ms, no test results were produced");

        Assert.Null(RepeatSteer.Steer("run_tests", value: "Slow.Tests"));
    }

    [Fact]
    public void Steer_ForTwoIndependentCallsAfterAnAnswerNamingNeither_StillSteers()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs"));
        RepeatSteer.Answered("3 members");

        Assert.Equal(
            "2 read_text calls in a row - these are ONE call: paths=[\"src/A.cs\", \"src/B.cs\"]",
            RepeatSteer.Steer("read_text", value: "src/B.cs"));
    }

    [Fact]
    public void Steer_ForARetryAfterAnError_SaysNothingBecauseTheSecondCallCorrectsTheFirst()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("get_symbol_source", value: "OrderService.Sumbit"));
        RepeatSteer.Answered("ERROR SymbolNotFound: 'OrderService.Sumbit' did not resolve");

        Assert.Null(RepeatSteer.Steer("get_symbol_source", value: "OrderService.Submit"));
    }

    [Fact]
    public void Steer_ForAMemberThePreviousSourceCalled_SaysNothingBecauseItsNameCameFromThatAnswer()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("get_symbol_source", value: "OrderRouter.Route"));
        RepeatSteer.Answered("public bool Route(Order order) => service.Submit(order);");

        Assert.Null(RepeatSteer.Steer("get_symbol_source", value: "OrderService.Submit"));
    }

    [Theory]
    [InlineData("delete", "true", true)]
    [InlineData("recursive", "true", true)]
    [InlineData("ref", "\"HEAD\"", true)]
    [InlineData("delete", "false", false)]
    [InlineData("content", "\"x\"", false)]
    public void Unbatchable_ForAWriteTheFilesEntriesCannotExpress_SuppressesTheRunSteer(string argument, string json, bool expected)
    {
        var parameters = new ModelContextProtocol.Protocol.CallToolRequestParams
        {
            Name = "write_text",
            Arguments = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
            {
                ["path"] = System.Text.Json.JsonElement.Parse("\"obj\""),
                [argument] = System.Text.Json.JsonElement.Parse(json),
            },
        };

        Assert.Equal(expected, RepeatSteer.Unbatchable(parameters, "write_text"));
    }

    [Theory]
    [InlineData("rows", "[{\"row\":\"I670\"}]", true, true)]
    [InlineData("section", "\"## Open\"", true, true)]
    [InlineData("row", "\"I670\"", true, false)]
    [InlineData("section", "\"## Open\"", false, false)]
    public void Unbatchable_ForAnEditTextMoveTheEditsEntriesCannotCarry_SuppressesTheRunSteer(string argument, string json, bool moved, bool expected) =>
            Assert.Equal(expected, RepeatSteer.Unbatchable(EditTextCall(argument, json, moved), "edit_text"));

    [Theory]
    [InlineData("edit_text")]
    [InlineData("write_text")]
    [InlineData("replace_symbol")]
    public void Steer_AfterAReplay_NeverOffersTheBatchAReplayCannotSend(string tool)
    {
        RepeatSteer.Forget();
        var replay = new ModelContextProtocol.Protocol.CallToolRequestParams
        {
            Name = tool,
            Arguments = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal) { ["retryWith"] = System.Text.Json.JsonSerializer.SerializeToElement("r3") },
        };

        Assert.Null(SteerFor(replay));
        Assert.Null(SteerFor(replay));
        Assert.Null(RepeatSteer.Steer(tool));
        Assert.NotNull(RepeatSteer.Steer(tool));
    }

    [Fact]
    public void Steer_ForARowsMoveAfterAnEdit_NeverOffersTheEditsBatchThatCannotCarryIt()
    {
        RepeatSteer.Forget();

        var move = EditTextCall("rows", "[{\"row\":\"I670\"}]", moved: true);

        Assert.Null(RepeatSteer.Steer("edit_text"));
        Assert.Null(SteerFor(move));
        Assert.Null(SteerFor(move));
    }

    [Fact]
    public void Steer_ForARunOfSingleRowMoves_NamesRowsRatherThanEdits()
    {
        RepeatSteer.Forget();

        Assert.Null(SteerFor(EditTextCall("row", "\"I669\"", moved: true)));

        var steer = SteerFor(EditTextCall("row", "\"I670\"", moved: true));

        Assert.NotNull(steer);
        Assert.Contains("pass rows=[...]", steer, StringComparison.Ordinal);
        Assert.Contains("ONE toPath=", steer, StringComparison.Ordinal);
        Assert.DoesNotContain("edits=", steer, StringComparison.Ordinal);
    }

    [Fact]
    public void Steer_ForARowMoveAfterAnInPlaceEdit_SaysNothingBecauseOneCallCannotCarryBoth()
    {
        RepeatSteer.Forget();

        Assert.Null(SteerFor(EditTextCall("oldText", "\"a\"", moved: false)));
        Assert.Null(SteerFor(EditTextCall("row", "\"I670\"", moved: true)));
    }

    [Fact]
    public void Steer_ForRowMovesFromDifferentSourceFiles_SaysNothingBecauseRowsTakesOnePath()
    {
        RepeatSteer.Forget();

        Assert.Null(SteerFor(EditTextCall("row", "\"I669\"", moved: true)));
        Assert.Null(SteerFor(EditTextCall("row", "\"I670\"", moved: true, path: "OTHER.md")));
    }

    private static string? SteerFor(ModelContextProtocol.Protocol.CallToolRequestParams call) =>
        RepeatSteer.Steer(call.Name, unbatchable: RepeatSteer.Unbatchable(call, call.Name), value: RepeatSteer.Argument(call, call.Name), mode: RepeatSteer.Mode(call));

    private static ModelContextProtocol.Protocol.CallToolRequestParams EditTextCall(string argument, string json, bool moved, string path = "IMPROVEMENTS.md")
    {
        var arguments = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
        {
            ["path"] = System.Text.Json.JsonSerializer.SerializeToElement(path),
            [argument] = System.Text.Json.JsonElement.Parse(json),
        };

        if (moved)
            arguments["toPath"] = System.Text.Json.JsonSerializer.SerializeToElement("IMPROVEMENTS-ARCHIVE.md");

        return new ModelContextProtocol.Protocol.CallToolRequestParams { Name = "edit_text", Arguments = arguments };
    }

    [Fact]
    public void Steer_ForTwoGuardProbes_NamesTheGuardsBatch_AndForTwoPlainStatusCalls_SaysNothing()
    {
        RepeatSteer.Forget();
        RepeatSteer.Steer("workspace_status");
        var plain = RepeatSteer.Steer("workspace_status");
        RepeatSteer.Forget();
        RepeatSteer.Steer("workspace_status", value: "ls src");
        var probes = RepeatSteer.Steer("workspace_status", value: "git commit");

        Assert.Null(plain);
        Assert.Equal("2 workspace_status calls in a row - these are ONE call: guards=[\"ls src\", \"git commit\"]", probes);
    }

    [Fact]
    public void Steer_ForARefReadAfterARangedRefRead_SaysNothingBecausePathsCannotCarryEitherPerEntry()
    {
        RepeatSteer.Forget();

        var ranged = SteerFor(ReadTextCall(("path", "\"A.md\""), ("ref", "\"v0.10.0\""), ("lines", "\"1-2\"")));
        var atRef = SteerFor(ReadTextCall(("path", "\"B.md\""), ("ref", "\"main\"")));

        Assert.Null(ranged);
        Assert.Null(atRef);
    }

    [Fact]
    public void Steer_ForARangesReadThenALinesRead_SaysNothingBecauseEachRangeBelongsToItsOwnFile()
    {
        RepeatSteer.Forget();

        var discontinuous = SteerFor(ReadTextCall(("path", "\"SKILL.md\""), ("ranges", "[\"418-422\", \"596-601\"]")));
        var lined = SteerFor(ReadTextCall(("path", "\"CHANGELOG.md\""), ("lines", "\"1-40\"")));

        Assert.Null(discontinuous);
        Assert.Null(lined);
    }

    [Fact]
    public void Unbatchable_ClassifiesEveryParameterReadTextDeclares()
    {
        string[] expressibleInPaths = ["path", "paths", "maxLines", "maxChars", "bytes", "tokens", "stamp", "headings", "maxLevel", "columns", "cellChars", "verbose", "workspace"];
        var declared = typeof(TerseSharp.Server.Tools.FileTools).GetMethod(nameof(TerseSharp.Server.Tools.FileTools.ReadText))!
            .GetParameters()
            .Where(parameter => parameter.ParameterType != typeof(CancellationToken))
            .Select(parameter => parameter.Name!)
            .ToArray();

        var unclassified = declared
            .Where(name => RepeatSteer.Unbatchable(ReadTextCall(("path", "\"a.md\""), (name, "1")), "read_text") == expressibleInPaths.Contains(name))
            .ToArray();

        Assert.NotEmpty(declared);
        Assert.All(expressibleInPaths, name => Assert.Contains(name, declared));
        Assert.Empty(unclassified);
    }

    private static ModelContextProtocol.Protocol.CallToolRequestParams ReadTextCall(params (string Name, string Json)[] arguments)
    {
        var map = new Dictionary<string, System.Text.Json.JsonElement>(arguments.Length, StringComparer.Ordinal);

        foreach (var (name, json) in arguments)
            map[name] = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(json);

        return new ModelContextProtocol.Protocol.CallToolRequestParams { Name = "read_text", Arguments = map };
    }
}

[CollectionDefinition(nameof(RepeatSteerCollection), DisableParallelization = true)]
public sealed class RepeatSteerCollection;
