using System.Text.Json;
using ModelContextProtocol.Protocol;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

[Collection(nameof(RepeatSteerCollection))]
public sealed class RepeatSteerModeTests
{
    [Fact]
    public void Steer_ForASecondCallWhoseDryRunDiffersFromTheFirst_SaysNothingBecauseOneCallCannotCarryBoth()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("replace_symbol", value: "SymbolEditService.Rewritten", mode: "dryRun=true;"));
        Assert.Null(RepeatSteer.Steer("replace_symbol", value: "OrderService.Submit", mode: string.Empty));
    }

    [Fact]
    public void Steer_ForCallsAgainstDifferentWorkspaces_SaysNothing()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs", mode: "workspace=\"agent-1\";"));
        Assert.Null(RepeatSteer.Steer("read_text", value: "src/B.cs", mode: "workspace=\"TerseSharp\";"));
    }

    [Fact]
    public void Steer_ForTwoCallsSharingTheirCallWideArguments_StillNamesTheConcreteBatch()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("replace_symbol", value: "OrderService.Submit", mode: "dryRun=true;"));
        Assert.Equal(
            "2 replace_symbol calls in a row - these are ONE call: symbolIds=[\"OrderService.Submit\", \"OrderService.Cancel\"]",
            RepeatSteer.Steer("replace_symbol", value: "OrderService.Cancel", mode: "dryRun=true;"));
    }

    [Fact]
    public void Steer_WhenTheModeChangesMidRun_CountsTheNewRunFromOne()
    {
        RepeatSteer.Forget();

        Assert.Null(RepeatSteer.Steer("read_text", value: "src/A.cs"));
        Assert.Null(RepeatSteer.Steer("read_text", value: "src/B.cs", mode: "verbose=true;"));
        Assert.Equal(
            "2 read_text calls in a row - these are ONE call: paths=[\"src/B.cs\", \"src/C.cs\"]",
            RepeatSteer.Steer("read_text", value: "src/C.cs", mode: "verbose=true;"));
    }

    [Fact]
    public void Mode_NamesOnlyTheCallWideArgumentsThatAreSet_InAFixedOrder()
    {
        var parameters = new CallToolRequestParams
        {
            Name = "replace_symbol",
            Arguments = new Dictionary<string, JsonElement>
            {
                ["verbose"] = JsonSerializer.SerializeToElement(false),
                ["symbolId"] = JsonSerializer.SerializeToElement("OrderService.Submit"),
                ["workspace"] = JsonSerializer.SerializeToElement("TerseSharp"),
                ["dryRun"] = JsonSerializer.SerializeToElement(true),
            },
        };

        Assert.Equal("dryRun=true;workspace=\"TerseSharp\";", RepeatSteer.Mode(parameters));
    }

    [Fact]
    public void Mode_ForACallWithNoArguments_IsEmpty() =>
        Assert.Equal(string.Empty, RepeatSteer.Mode(new CallToolRequestParams { Name = "read_text" }));

    [Fact]
    public void Steer_ForTwoRunTestsCallsSharingAProjectThatDifferOnlyInTest_NamesTheTestsBatch()
    {
        RepeatSteer.Forget();

        Assert.Null(RunTestsSteer(RunTestsCall(("project", "\"tests/U.csproj\""), ("test", "\"Ns.ATests\""))));
        Assert.Equal(
            "2 run_tests calls in a row - these are ONE call: tests=[\"Ns.ATests\", \"Ns.BTests\"]",
            RunTestsSteer(RunTestsCall(("project", "\"tests/U.csproj\""), ("test", "\"Ns.BTests\""))));
    }

    [Fact]
    public void Steer_ForTwoRunTestsCallsNamingATestInDifferentProjects_SaysNothingBecauseTestsTakesOneProject()
    {
        RepeatSteer.Forget();

        Assert.Null(RunTestsSteer(RunTestsCall(("project", "\"tests/U.csproj\""), ("test", "\"Ns.ATests\""))));
        Assert.Null(RunTestsSteer(RunTestsCall(("project", "\"tests/E.csproj\""), ("test", "\"Ns.BTests\""))));
    }

    [Fact]
    public void Steer_ForTwoRunTestsCallsThatDifferOnlyInProject_StillNamesTheProjectsBatch()
    {
        RepeatSteer.Forget();

        Assert.Null(RunTestsSteer(RunTestsCall(("project", "\"tests/U.csproj\""))));
        Assert.Equal(
            "2 run_tests calls in a row - these are ONE call: projects=[\"tests/U.csproj\", \"tests/E.csproj\"]",
            RunTestsSteer(RunTestsCall(("project", "\"tests/E.csproj\""))));
    }

    [Fact]
    public void Steer_ForARunTestsCallAlreadyCarryingTests_SaysNothingAndBreaksTheRun()
    {
        RepeatSteer.Forget();

        Assert.Null(RunTestsSteer(RunTestsCall(("test", "\"Ns.ATests\""))));
        Assert.Null(RunTestsSteer(RunTestsCall(("tests", "[\"Ns.BTests\", \"Ns.CTests\"]"))));
        Assert.Null(RunTestsSteer(RunTestsCall(("test", "\"Ns.DTests\""))));
    }

    [Theory]
    [InlineData("changed_files", "{\"path\":\"src\"}", "{\"path\":\"tests\",\"staged\":true}")]
    [InlineData("changed_files", "{}", "{\"staged\":true}")]
    [InlineData("diff_text", "{\"path\":\"a.md\"}", "{\"path\":\"b.md\",\"baseRef\":\"main\"}")]
    [InlineData("search_text", "{\"query\":\"One\",\"glob\":\"a/**\"}", "{\"query\":\"Two\",\"glob\":\"b/**\"}")]
    [InlineData("search_text", "{\"query\":\"One\"}", "{\"query\":\"Two\",\"root\":\"C:/logs\"}")]
    public void Steer_ForTwoCallsOneBatchCannotCarry_SaysNothing(string tool, string first, string second)
    {
        RepeatSteer.Forget();

        Assert.Null(SteerFor(tool, first));
        Assert.Null(SteerFor(tool, second));
    }

    [Fact]
    public void Steer_ForTwoSearchesOfTheSameFiles_StillNamesTheQueriesBatch()
    {
        RepeatSteer.Forget();

        Assert.Null(SteerFor("search_text", "{\"query\":\"One\",\"glob\":\"a/**\"}"));
        Assert.Equal(
            "2 search_text calls in a row - these are ONE call: queries=[\"One\", \"Two\"]",
            SteerFor("search_text", "{\"query\":\"Two\",\"glob\":\"a/**\"}"));
    }

    private static string? SteerFor(string tool, string arguments) =>
        RunTestsSteer(new CallToolRequestParams { Name = tool, Arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments) });

    private static string? RunTestsSteer(CallToolRequestParams call) =>
        RepeatSteer.Steer(call.Name, RepeatSteer.Batched(call, call.Name), RepeatSteer.Unbatchable(call, call.Name), RepeatSteer.Argument(call, call.Name), RepeatSteer.Mode(call));

    private static CallToolRequestParams RunTestsCall(params (string Name, string Json)[] arguments) => new()
    {
        Name = "run_tests",
        Arguments = arguments.ToDictionary(argument => argument.Name, argument => JsonSerializer.Deserialize<JsonElement>(argument.Json), StringComparer.Ordinal),
    };
}
