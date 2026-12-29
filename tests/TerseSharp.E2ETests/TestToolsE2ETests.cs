using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed partial class TestToolsE2ETests(TerseServerFixture server)
{
    private const string TestProject = "tests/Fixture.Trading.Tests/Fixture.Trading.Tests.csproj";

    [Fact]
    public async Task RunTests_OnAFailingProject_ReportsCountersFailuresAndFrames()
    {
        var text = await RunAsync(new() { ["project"] = TestProject });

        Assert.True(Tokens(text) <= 500, text);
        Assert.StartsWith("3 failures", text, StringComparison.Ordinal);
        Assert.Contains("passed=3 failed=3 skipped=1 total=7", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion", text, StringComparison.Ordinal);
        Assert.Contains("Expected: 4", text, StringComparison.Ordinal);
        Assert.Contains("Actual:   5", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException : probe boom", text, StringComparison.Ordinal);
        Assert.Contains("at tests/Fixture.Trading.Tests/DeliberateOutcomesTests.cs:70", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAnExactTestName_RunsThatTestAlone()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion",
        });

        Assert.Contains("passed=0 failed=1 skipped=0 total=1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Throws", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAClassPrefix_RunsEveryTestOfThatClass()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests",
        });

        Assert.Contains("total=7", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithBothTestAndFilter_IsRefused()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Passes",
            ["filter"] = "FullyQualifiedName~Passes",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("test and filter cannot be combined", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAFilterThatMatchesNothing_WarnsInsteadOfLookingGreen()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["filter"] = "FullyQualifiedName~NoSuchTestAnywhere",
        });

        Assert.Contains("total=0", text, StringComparison.Ordinal);
        Assert.Contains("WARNING no test matched filter", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_OnAMissingProject_DoesNotClaimZeroFailures()
    {
        var text = await RunAsync(new() { ["project"] = "tests/Nope/Nope.csproj" });

        Assert.DoesNotContain("0 failures", text, StringComparison.Ordinal);
        Assert.StartsWith("ERROR ProjectNotFound", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithIncludePassedAndSlowest_ListsPassingAndSlowestTests()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["includePassed"] = true,
            ["slowest"] = 2,
        });

        Assert.Contains("PASS Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds", text, StringComparison.Ordinal);
        Assert.Contains("SLOW Fixture.Trading.Tests.DeliberateOutcomesTests.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithNoBuild_ReusesTheExistingBinaries()
    {
        await RunAsync(new() { ["project"] = TestProject });

        var text = await RunAsync(new() { ["project"] = TestProject, ["noBuild"] = true });

        Assert.Contains("passed=3 failed=3 skipped=1 total=7", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_OnASolutionWithoutTestProjects_IsNotReportedAsGreen()
    {
        var text = await RunAsync([]);

        Assert.True(
            text.Contains("WARNING", StringComparison.Ordinal) || text.Contains("FAILED", StringComparison.Ordinal),
            text);
    }

    [Fact]
    public async Task RunTests_ThatExceedsItsTimeout_SaysSoInsteadOfClaimingSuccess()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["timeoutSeconds"] = 1,
            ["properties"] = new[] { "TerseStallBuild=true" },
        });

        Assert.Contains("FAILED timed out after", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 failures", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RerunFailed_AfterAFailingRun_RunsOnlyTheFailures()
    {
        await RunAsync(new() { ["project"] = TestProject });

        var text = await server.CallAsync("rerun_failed", new() { ["noBuild"] = true });

        Assert.Contains("passed=0 failed=3 skipped=0 total=3", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.Throws", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.FailsWithData(volume: 0)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_OnATestProject_NamesEveryTestWithoutRunningThem()
    {
        var text = await server.CallAsync("list_tests", new() { ["project"] = TestProject });

        Assert.StartsWith("7 tests", text, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading.Tests.DeliberateOutcomesTests.SkippedByDesign", text, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading.Tests.DeliberateOutcomesTests.PassesWithData(volume: 1)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FAIL", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAParameterizedTestName_EscapesTheFilterAndRunsThatCase()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.PassesWithData(volume: 1)",
            ["verbose"] = true,
        });

        Assert.Contains("passed=2 failed=0 skipped=0 total=2", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_WithContains_KeepsOnlyMatchingNames()
    {
        var text = await server.CallAsync("list_tests", new()
        {
            ["project"] = TestProject,
            ["contains"] = "FailsAssertion",
        });

        Assert.StartsWith("1 tests", text, StringComparison.Ordinal);
        Assert.Contains("DeliberateOutcomesTests.FailsAssertion", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DeliberateOutcomesTests.Throws", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_GreenRun_StaysTiny()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["force"] = true,
        });

        var verdict = text.Split('\n')[0];

        Assert.StartsWith("run_tests PASSED", verdict, StringComparison.Ordinal);
        Assert.Contains("passed=1 skipped=0 total=1", verdict, StringComparison.Ordinal);
        Assert.DoesNotContain("slowAssembly=", verdict, StringComparison.Ordinal);
        Assert.All(text.Split('\n').Skip(1), line => Assert.True(IsFraming(line), line));
        Assert.True(Tokens(verdict) <= 40, text);
    }

    private Task<string> RunAsync(Dictionary<string, object?> arguments) => server.CallAsync("run_tests", arguments);

    private static int Tokens(string text) => (text.Length + 3) / 4;
    [Fact]
    public async Task RunTests_WithVerbose_KeepsTheFullReportOnAGreenRun()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["verbose"] = true,
        });

        Assert.Contains("0 failures", text, StringComparison.Ordinal);
        Assert.Contains("passed=1 failed=0 skipped=0 total=1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAProjectName_ResolvesItToTheProjectFile()
    {
        var text = await RunAsync(new()
        {
            ["project"] = "Fixture.Trading.Tests",
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["force"] = true,
        });

        Assert.StartsWith("run_tests PASSED", text, StringComparison.Ordinal);
        Assert.Contains("passed=1 skipped=0 total=1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MSB1009", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAnUnknownProjectName_NamesTheSolutionsProjectsInsteadOfFailingInsideMSBuild()
    {
        var text = await RunAsync(new() { ["project"] = "Fixture.Trading.Hosting" });

        Assert.StartsWith("ERROR ProjectNotFound", text, StringComparison.Ordinal);
        Assert.Contains("closest: Fixture.Trading", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MSB1009", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_WithAProjectNameFromTheSolution_ResolvesItThroughTheSolutionsProjectList()
    {
        Assert.False(
            Directory.Exists(Path.Combine(TerseServerFixture.FixtureRoot, "Fixture.Trading")),
            "the name must not resolve as a path, or the solution lookup is not what answered");

        var text = await server.CallAsync("build", new() { ["project"] = "Fixture.Trading" });

        Assert.StartsWith("build ok", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MSB1009", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_WithAProjectName_ResolvesItToTheProjectFile()
    {
        var text = await server.CallAsync("list_tests", new() { ["project"] = "Fixture.Trading.Tests" });

        Assert.StartsWith("7 tests", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WhenTheOutputIsLockedByAnotherProcess_WarnsAndKeepsTheWorkspaceLoadedInsteadOfUnloadingIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to overwrite an open file");
        Assert.SkipWhen(HostedByDotnet(), "a holder named dotnet may be this server's own MSBuild host, so the unload-and-retry path is taken instead");

        var project = Path.Combine(TerseServerFixture.FixtureRoot, "tests", "Fixture.Trading.Tests");
        var output = Path.Combine(project, "bin", "Debug", "net11.0", "Fixture.Trading.Tests.dll");

        await RunAsync(new() { ["project"] = TestProject });

        Assert.True(File.Exists(output), output);

        File.SetLastWriteTimeUtc(Path.Combine(project, "DeliberateOutcomesTests.cs"), DateTime.UtcNow);

        using (new FileStream(output, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var text = await RunAsync(new() { ["project"] = TestProject });

            Assert.Contains("WARNING a locked output file blocked the operation", text, StringComparison.Ordinal);
            Assert.Contains("the workspace was NOT unloaded and the test run was not retried", text, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTE the workspace was unloaded", text, StringComparison.Ordinal);
        }

        Assert.Contains("passed=3 failed=3 skipped=1 total=7", await RunAsync(new() { ["project"] = TestProject }), StringComparison.Ordinal);
    }

    private static bool HostedByDotnet()
    {
        using var self = Process.GetCurrentProcess();

        return self.ProcessName.Equals("dotnet", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunTests_WithChanged_WhenNoTestProjectDependsOnTheChange_RunsEverythingAndSaysWhy()
    {
        const string Probe = "src/Fixture.Trading/SelectionProbe.cs";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "namespace Fixture.Trading;\n\npublic sealed record SelectionProbe(int Value);\n",
            ["force"] = true,
        });

        try
        {
            var text = await RunAsync(new() { ["changed"] = true });

            Assert.True(
                text.Contains("NOTE changed=true ran every test project - no test project depends", StringComparison.Ordinal),
                text);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task RunTests_WithChangedAndAnExplicitProject_RunsThatProjectWithoutSelecting()
    {
        var text = await RunAsync(new() { ["changed"] = true, ["project"] = TestProject });

        Assert.DoesNotContain("NOTE changed=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_GreenAndVerbose_ShowsWhatTheTestHostPrinted()
    {
        var text = await RunAsync(new()
        {
            ["project"] = "Fixture.Trading.Tests",
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["verbose"] = true,
        });

        Assert.Contains("passed=1", text, StringComparison.Ordinal);
        Assert.Contains("fixture-host-exit-marker", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_GreenWithoutVerbose_HidesWhatTheTestHostPrinted()
    {
        var text = await RunAsync(new()
        {
            ["project"] = "Fixture.Trading.Tests",
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["force"] = true,
        });

        Assert.StartsWith("run_tests PASSED", text, StringComparison.Ordinal);
        Assert.DoesNotContain("fixture-host-exit-marker", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithRunSettings_ReachesVSTestAndBoundsTheRunInsideTheAssembly()
    {
        var text = await RunAsync(new()
        {
            ["project"] = TestProject,
            ["runSettings"] = new[] { "xUnit.MaxParallelThreads=1", "xUnit.StopOnFail=true" },
        });

        Assert.Contains("failed=1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("failed=3", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithARunSettingsEntryThatIsNotNameValue_IsRefusedBeforeAnythingRuns()
    {
        var text = await RunAsync(new() { ["project"] = TestProject, ["runSettings"] = new[] { "MaxParallelThreads" } });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("runSettings entry MaxParallelThreads is not Name=Value", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WhenItBuilt_CarriesTheBuildVerdictOnTheSameLineAsTheTestVerdict()
    {
        var built = await server.CallAsync("run_tests", new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["force"] = true,
        });

        var skipped = await server.CallAsync("run_tests", new()
        {
            ["project"] = TestProject,
            ["test"] = "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
            ["noBuild"] = true,
            ["force"] = true,
        });

        var verdict = built.Split('\n')[0];

        Assert.StartsWith("run_tests PASSED", verdict, StringComparison.Ordinal);
        Assert.Contains("build=ok errors=0 warnings=", verdict, StringComparison.Ordinal);
        Assert.All(built.Split('\n').Skip(1), line => Assert.True(IsFraming(line), line));

        Assert.StartsWith("run_tests PASSED", skipped, StringComparison.Ordinal);
        Assert.DoesNotContain("build=ok", skipped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithSeveralTests_RunsAllOfThemInOneCall()
    {
        var text = await server.CallAsync("run_tests", new()
        {
            ["project"] = TestProject,
            ["tests"] = new[]
            {
                "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
                "Fixture.Trading.Tests.DeliberateOutcomesTests.SkippedByDesign",
            },
            ["timeoutSeconds"] = 300,
        });

        Assert.Contains("total=2", text, StringComparison.Ordinal);
        Assert.Contains("passed=1", text, StringComparison.Ordinal);
        Assert.Contains("skipped=1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ran 0 tests", text, StringComparison.Ordinal);
    }

    private static bool IsFraming(string line) => ToolCensus.IsFraming(line);

    [Fact]
    public async Task RerunFailed_WithTestsAndExclude_ReplaysOnlyThoseAndNamesWhatItSkipped()
    {
        await RunAsync(new() { ["project"] = TestProject });

        var text = await server.CallAsync("rerun_failed", new()
        {
            ["noBuild"] = true,
            ["tests"] = new[] { "DeliberateOutcomesTests" },
            ["exclude"] = new[] { "Throws", "FailsWithData" },
        });

        Assert.Contains("passed=0 failed=1 skipped=0 total=1", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.Throws", text, StringComparison.Ordinal);
        Assert.Contains("NOTE partial rerun - 1 of 3 remembered failure(s) re-run", text, StringComparison.Ordinal);
        Assert.Contains("were NOT verified", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RerunFailed_WhoseFilterMatchesNoRememberedFailure_IsRefusedInsteadOfReplayingEverything()
    {
        await RunAsync(new() { ["project"] = TestProject });

        var text = await server.CallAsync("rerun_failed", new()
        {
            ["noBuild"] = true,
            ["tests"] = new[] { "NoSuchFailureAnywhere" },
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("no remembered failure matched", text, StringComparison.Ordinal);
        Assert.Contains("3 remembered", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("total=3", text, StringComparison.Ordinal);
    }

    private const string PassingTest = "Fixture.Trading.Tests.DeliberateOutcomesTests.Passes";

    private const string FailingTest = "Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion";

    [Fact]
    public async Task RunTests_RepeatedWithNothingWrittenInBetween_AnswersUnchangedInsteadOfRunningAgain()
    {
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = TestProject,
            ["test"] = PassingTest,
            ["timeoutSeconds"] = 400,
        };

        var first = await server.CallAsync("run_tests", [with(arguments)]);
        var second = first;

        for (var attempt = 0; attempt < 30; attempt++)
        {
            second = await server.CallAsync("run_tests", [with(arguments)]);

            if (second.StartsWith("run_tests UNCHANGED", StringComparison.Ordinal))
                break;

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.StartsWith("run_tests PASSED", first, StringComparison.Ordinal);
        Assert.StartsWith("run_tests UNCHANGED", second, StringComparison.Ordinal);
        Assert.Contains("nothing was written since this exact call", second, StringComparison.Ordinal);
        Assert.Contains("force=true re-runs it", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_RepeatedWithForce_RunsAgainInsteadOfReplayingTheVerdict()
    {
        await server.CallAsync("run_tests", new() { ["project"] = TestProject, ["test"] = PassingTest, ["timeoutSeconds"] = 500 });

        var forced = await server.CallAsync("run_tests", new() { ["project"] = TestProject, ["test"] = PassingTest, ["timeoutSeconds"] = 500, ["force"] = true });

        Assert.StartsWith("run_tests PASSED", forced, StringComparison.Ordinal);
        Assert.DoesNotContain("UNCHANGED", forced, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_ThatFailed_IsNeverReplayedAsUnchanged()
    {
        var first = await RunAsync(new() { ["project"] = TestProject, ["test"] = FailingTest, ["timeoutSeconds"] = 450 });
        var second = await RunAsync(new() { ["project"] = TestProject, ["test"] = FailingTest, ["timeoutSeconds"] = 450 });

        Assert.Contains("failed=1", first, StringComparison.Ordinal);
        Assert.Contains("failed=1", second, StringComparison.Ordinal);
        Assert.DoesNotContain("UNCHANGED", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RerunFailed_RepeatedWithNothingWrittenInBetween_StillRunsBecauseItsArgumentsDoNotNameItsFailureList()
    {
        await RunAsync(new() { ["project"] = TestProject, ["timeoutSeconds"] = 460 });

        var first = await server.CallAsync("rerun_failed", new() { ["noBuild"] = true, ["timeoutSeconds"] = 460 });
        var second = await server.CallAsync("rerun_failed", new() { ["noBuild"] = true, ["timeoutSeconds"] = 460 });

        Assert.Contains("failed=3", first, StringComparison.Ordinal);
        Assert.Contains("failed=3", second, StringComparison.Ordinal);
        Assert.DoesNotContain("UNCHANGED", second, StringComparison.Ordinal);
        Assert.DoesNotContain("repeat #", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_RepeatedWithNothingWrittenInBetween_AnswersUnchangedInsteadOfBuildingAgain()
    {
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = TestProject,
            ["properties"] = new[] { "TerseUnchangedProbe=1" },
        };

        var first = await server.CallAsync("build", [with(arguments)]);
        var second = first;

        for (var attempt = 0; attempt < 30; attempt++)
        {
            second = await server.CallAsync("build", [with(arguments)]);

            if (second.StartsWith("build UNCHANGED", StringComparison.Ordinal))
                break;

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        var forced = await server.CallAsync("build", new(arguments) { ["force"] = true });

        Assert.StartsWith("build ok", first, StringComparison.Ordinal);
        Assert.StartsWith("build UNCHANGED", second, StringComparison.Ordinal);
        Assert.Contains("force=true re-runs it", second, StringComparison.Ordinal);
        Assert.StartsWith("build ok", forced, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_RepeatedAfterAnExternalEditTheWatcherHasNotDrained_RunsAgainInsteadOfReplayingStale()
    {
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = TestProject,
            ["test"] = PassingTest,
            ["timeoutSeconds"] = 420,
        };

        var source = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");
        var bytes = await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(source);

        var first = await server.CallAsync("run_tests", [with(arguments)]);
        var primed = await ReplayedOnceSettledAsync(arguments);

        Assert.StartsWith("run_tests PASSED", first, StringComparison.Ordinal);
        Assert.StartsWith("run_tests UNCHANGED", primed, StringComparison.Ordinal);

        try
        {
            var before = await SyncCounters.ReadAsync(server);

            await File.WriteAllBytesAsync(source, [.. bytes, (byte)'\n'], TestContext.Current.CancellationToken);

            var repeat = await RanOnceSeenAsync(arguments, before);

            Assert.StartsWith("run_tests PASSED", repeat, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTE re-ran", repeat, StringComparison.Ordinal);
        }
        finally
        {
            await FixtureFile.RestoreAsync(source, bytes, stamp);
        }
    }

    [Fact]
    public async Task RunTests_RepeatedAfterAnEditMadeOutsideTerse_AnswersNoRepeatNoteBecauseItIsACorrectReRun()
    {
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = TestProject,
            ["test"] = PassingTest,
            ["timeoutSeconds"] = 420,
        };

        var source = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");
        var bytes = await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(source);

        await server.CallAsync("run_tests", [with(arguments)]);

        try
        {
            var before = await WatcherGenerationAsync();

            await File.WriteAllBytesAsync(source, [.. bytes, (byte)'\n'], TestContext.Current.CancellationToken);
            await WatcherMovedAsync(before);

            var repeat = await server.CallAsync("run_tests", [with(arguments)]);

            Assert.Contains("passed=", repeat, StringComparison.Ordinal);
            Assert.DoesNotContain("repeat #", repeat, StringComparison.Ordinal);
            Assert.DoesNotContain("file watcher reported", repeat, StringComparison.Ordinal);
        }
        finally
        {
            await FixtureFile.RestoreAsync(source, bytes, stamp);
        }
    }

    private async Task<string> WatcherGenerationAsync()
    {
        var status = await server.CallAsync("workspace_status", new() { ["verbose"] = true });

        return MyRegex().Match(status).Groups[1].Value;
    }

    private async Task WatcherMovedAsync(string before)
    {
        for (var attempt = 0; attempt < 100 && await WatcherGenerationAsync() == before; attempt++)
            await Task.Delay(100, TestContext.Current.CancellationToken);
    }

    private async Task<string> RanOnceSeenAsync(Dictionary<string, object?> arguments, string before)
    {
        var answer = await server.CallAsync("run_tests", [with(arguments)]);

        if (!answer.StartsWith("run_tests UNCHANGED", StringComparison.Ordinal))
            return answer;

        Assert.NotEqual(before, await SyncCounters.MovedAsync(server, before));

        return await server.CallAsync("run_tests", [with(arguments)]);
    }

    private async Task<string> ReplayedOnceSettledAsync(Dictionary<string, object?> arguments)
    {
        var answer = string.Empty;

        for (var attempt = 0; attempt < 5 && !answer.StartsWith("run_tests UNCHANGED", StringComparison.Ordinal); attempt++)
            answer = await server.CallAsync("run_tests", [with(arguments)]);

        return answer;
    }

    [Fact]
    public async Task RerunFailed_AfterANarrowerGreenRun_StillReplaysTheWiderRunsFailures()
    {
        await RunAsync(new() { ["project"] = TestProject });
        var narrower = await RunAsync(new() { ["project"] = TestProject, ["test"] = PassingTest, ["timeoutSeconds"] = 450 });

        var text = await server.CallAsync("rerun_failed", new() { ["noBuild"] = true });

        Assert.Contains("PASSED", narrower, StringComparison.Ordinal);
        Assert.Contains("passed=0 failed=3 skipped=0 total=3", text, StringComparison.Ordinal);
        Assert.Contains("FAIL Fixture.Trading.Tests.DeliberateOutcomesTests.FailsAssertion", text, StringComparison.Ordinal);
        Assert.DoesNotContain("no failing test is remembered", text, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"gen=(\S+)")]
    private static partial Regex MyRegex();

    [Fact]
    public async Task RunTests_WithSeveralTestsOneOfWhichRanNothing_NamesTheEntryThatRanNothing()
    {
        var text = await server.CallAsync("run_tests", new()
        {
            ["project"] = TestProject,
            ["tests"] = new[]
            {
                "Fixture.Trading.Tests.DeliberateOutcomesTests.Succeeds",
                "Fixture.Trading.Tests.DeliberateOutcomesTests.NoSuchTestAnywhere",
            },
            ["timeoutSeconds"] = 300,
        });

        Assert.Contains("total=1", text, StringComparison.Ordinal);
        Assert.Contains("tests= entry 2 'Fixture.Trading.Tests.DeliberateOutcomesTests.NoSuchTestAnywhere' ran 0 tests", text, StringComparison.Ordinal);
        Assert.DoesNotContain("entry 1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_WithProjects_ListsEachUnderItsOwnProjectLine()
    {
        var text = await server.CallAsync("list_tests", new() { ["projects"] = new[] { "Fixture.Trading.Tests", "NoSuchProject" } });

        Assert.StartsWith("1/2 projects", text, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading.Tests\n", text, StringComparison.Ordinal);
        Assert.Contains("NoSuchProject\nERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_RedTwiceForTheSameScope_EndsTheSecondAnswerWithRerunFailed()
    {
        var arguments = new Dictionary<string, object?> { ["project"] = TestProject, ["test"] = FailingTest, ["timeoutSeconds"] = 420 };

        await server.CallAsync("run_tests", [with(arguments)]);
        var second = await server.CallAsync("run_tests", [with(arguments)]);

        Assert.Contains("failed=1", second, StringComparison.Ordinal);
        Assert.Contains("\n\nnext: rerun_failed", second, StringComparison.Ordinal);
    }
}
