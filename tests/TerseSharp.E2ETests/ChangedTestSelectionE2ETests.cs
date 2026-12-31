
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace TerseSharp.E2ETests;

public sealed class ChangedTestSelectionE2ETests
{
    private static readonly string SelectionRoot =
        Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution");

    private static readonly string AdderPath =
        Path.Combine(SelectionRoot, "src", "Selection.Core", "Adder.cs");

    [Fact]
    public async Task RunTests_WithChanged_RunsOnlyTheTestProjectThatDependsOnTheChangeAndNamesTheSkippedOne()
    {
        var before = await File.ReadAllTextAsync(AdderPath, TestContext.Current.CancellationToken);
        var server = await StartAsync();

        try
        {
            await CallAsync(server, "build", []);
            await CallAsync(server, "load_workspace", new()
            {
                ["path"] = Path.Combine(SelectionRoot, "SelectionSolution.slnx"),
                ["reload"] = true,
            });

            var edit = await CallAsync(server, "replace_symbol_body", new()
            {
                ["symbolId"] = "M:Selection.Core.Adder.Add(System.Int32,System.Int32)",
                ["body"] = "=> right + left;",
            });

            var text = await CallAsync(server, "run_tests", new() { ["changed"] = true, ["timeoutSeconds"] = 600 });

            Assert.DoesNotContain("ERROR", edit, StringComparison.Ordinal);
            Assert.Contains("Selection.Core.Tests", text, StringComparison.Ordinal);
            Assert.Contains("Selection.Other.Tests", text, StringComparison.Ordinal);
            Assert.Contains("skipped", text, StringComparison.Ordinal);
            Assert.Contains("PASSED", text, StringComparison.Ordinal);
            Assert.Contains("total=1", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            await FixtureFile.RestoreAsync(AdderPath, before);
        }
    }

    [Fact]
    public async Task RunTests_WithChangedAndNothingModified_RunsEveryTestProjectAndSaysWhy()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "run_tests", new() { ["changed"] = true, ["timeoutSeconds"] = 600 });

            Assert.Contains("total=2", text, StringComparison.Ordinal);
            Assert.Contains("no document", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_ForAFailureThatPrintsAWholeRecord_CutsItAndNamesTheFileHoldingTheFullText()
    {
        var root = IsolatedSelectionCopy();
        await File.WriteAllTextAsync(
            Path.Combine(root, "tests", "Selection.Core.Tests", "ParityTests.cs"),
            "using Xunit;\n\nnamespace Selection.CoreTests;\n\npublic sealed class ParityTests\n{\n    [Fact]\n    public void Records_Match() => Assert.Fail(\"HEAD\" + new string('x', 60000) + \"TAIL\");\n}\n",
            TestContext.Current.CancellationToken);
        var server = await StartAsync(root);

        try
        {
            var text = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Core.Tests", ["timeoutSeconds"] = 600 });
            var saved = text.Split('\n').Single(static line => line.StartsWith("full text of every failure: ", StringComparison.Ordinal))["full text of every failure: ".Length..].Trim();

            Assert.InRange(text.Length, 1000, 6000);
            Assert.Contains("HEADxxx", text, StringComparison.Ordinal);
            Assert.Contains("xxxTAIL", text, StringComparison.Ordinal);
            Assert.Contains("HEAD" + new string('x', 60000) + "TAIL", await File.ReadAllTextAsync(saved, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            File.Delete(saved);
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    [Theory]
    [InlineData("search_text")]
    [InlineData("search_regex")]
    public async Task Search_WithScope_KeepsOnlyTheFilesOfThatHalfsProjects(string tool)
    {
        var server = await StartAsync();

        try
        {
            var src = await CallAsync(server, tool, new() { ["query"] = "namespace", ["scope"] = "src" });
            var test = await CallAsync(server, tool, new() { ["query"] = "namespace", ["scope"] = "test" });

            var props = await CallAsync(server, tool, new() { ["query"] = "Project", ["glob"] = "Directory.Build.props", ["scope"] = "src" });

            Assert.StartsWith("0 matches", props, StringComparison.Ordinal);
            Assert.Contains("Adder.cs", src, StringComparison.Ordinal);
            Assert.DoesNotContain("Selection.Core.Tests", src, StringComparison.Ordinal);
            Assert.Contains("AdderTests.cs", test, StringComparison.Ordinal);
            Assert.Contains("StandaloneTests.cs", test, StringComparison.Ordinal);
            Assert.DoesNotContain("Adder.cs", test, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static Task<TerseServerProcess> StartAsync() => StartAsync(SelectionRoot);

    private static Task<TerseServerProcess> StartAsync(string root) => TerseServerProcess.StartAsync(
        root,
        [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "SelectionSolution.slnx")],
        TestContext.Current.CancellationToken);

    private static string IsolatedSelectionCopy()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-selection-" + Guid.NewGuid().ToString("N"));

        TerseTempSolution.Copy(SelectionRoot, root);

        return root;
    }

    private static Task<string> CallAsync(TerseServerProcess server, string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ImpactOf_WithTests_NamesTheTestClassThatReferencesTheSymbolAsAReadyRunTestsArgument()
    {
        var server = await StartAsync();

        try
        {
            var built = await CallAsync(server, "build", []);

            Assert.DoesNotContain("ERROR", built, StringComparison.Ordinal);

            var reloaded = await CallAsync(server, "load_workspace", new() { ["reload"] = true });

            Assert.DoesNotContain("ERROR", reloaded, StringComparison.Ordinal);

            var without = await CallAsync(server, "find_usages", new() { ["symbolId"] = "Adder.Add", ["impact"] = true });
            var with = await CallAsync(server, "find_usages", new() { ["symbolId"] = "Adder.Add", ["impact"] = true, ["tests"] = true });

            Assert.Contains("(test=2)", without, StringComparison.Ordinal);
            Assert.DoesNotContain("run_tests test=", without, StringComparison.Ordinal);
            Assert.Contains("tests: run_tests test=AdderTests", with, StringComparison.Ordinal);
            Assert.DoesNotContain("run_tests test=StandaloneTests", with, StringComparison.Ordinal);
            Assert.DoesNotContain("run_tests test=AdderProbe", with, StringComparison.Ordinal);
            Assert.Contains("AdderProbe.cs", with, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC", with, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_WithAConcurrentBatchOfTwoProjects_MergesBothIntoTheVerdictParallelOneReaches()
    {
        var server = await StartAsync();

        try
        {
            var concurrent = await CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests", "Selection.Other.Tests" },
                ["timeoutSeconds"] = 600,
            });

            var serial = await CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests", "Selection.Other.Tests" },
                ["parallel"] = 1,
                ["timeoutSeconds"] = 600,
            });

            Assert.StartsWith("run_tests PASSED", concurrent, StringComparison.Ordinal);
            Assert.StartsWith("run_tests PASSED", serial, StringComparison.Ordinal);
            Assert.Contains("Selection.Core.Tests:1", concurrent, StringComparison.Ordinal);
            Assert.Contains("Selection.Other.Tests:1", concurrent, StringComparison.Ordinal);
            Assert.Equal("run_tests PASSED  passed=2 skipped=0 total=2 ", Verdict(concurrent));
            Assert.Equal(Verdict(serial), Verdict(concurrent));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static string Verdict(string response) =>
        response.IndexOf("durationMs=", StringComparison.Ordinal) is var marker && marker < 0
            ? response
            : response[..marker];

    [Fact]
    public async Task RunTests_WithNoBuildAfterASourceChangedSinceTheBuild_IsRefusedNamingTheFileAndForceRunsItWithAWarning()
    {
        var standalone = Path.Combine(SelectionRoot, "tests", "Selection.Other.Tests", "StandaloneTests.cs");
        var written = File.GetLastWriteTimeUtc(standalone);
        var server = await StartAsync();

        try
        {
            await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Other.Tests", ["timeoutSeconds"] = 600 });
            var fresh = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Other.Tests", ["noBuild"] = true, ["force"] = true });
            File.SetLastWriteTimeUtc(standalone, DateTime.UtcNow.AddMinutes(10));
            var stale = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Other.Tests", ["noBuild"] = true, ["force"] = true });
            var refused = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Other.Tests", ["noBuild"] = true });

            Assert.StartsWith("run_tests PASSED", fresh, StringComparison.Ordinal);
            Assert.DoesNotContain("older than its sources", fresh, StringComparison.Ordinal);
            Assert.Contains("WARNING noBuild=true ran a binary older than its sources: Selection.Other.Tests", stale, StringComparison.Ordinal);
            Assert.Contains("StandaloneTests.cs", stale, StringComparison.Ordinal);
            Assert.StartsWith("ERROR InvalidArgument: noBuild=true would run 1 binary(ies) older than their sources: Selection.Other.Tests", refused, StringComparison.Ordinal);
            Assert.Contains("force=true", refused, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            File.SetLastWriteTimeUtc(standalone, written);
        }
    }

    [Fact]
    public async Task RunTests_WithNoBuildAfterABuildThatOnlyRecompiledAReferencedLibrary_WarnsOnlyOnceThatLibraryIsUnbuilt()
    {
        var adder = Path.Combine(SelectionRoot, "src", "Selection.Core", "Adder.cs");
        var original = await File.ReadAllTextAsync(adder, TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(adder);
        var server = await StartAsync();

        try
        {
            await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Core.Tests", ["timeoutSeconds"] = 600 });
            await File.WriteAllTextAsync(adder, original + "\n// body-only change\n", TestContext.Current.CancellationToken);
            await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Core.Tests", ["timeoutSeconds"] = 600, ["force"] = true });
            var rebuilt = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Core.Tests", ["noBuild"] = true, ["force"] = true });
            File.SetLastWriteTimeUtc(adder, DateTime.UtcNow.AddMinutes(10));
            var unbuilt = await CallAsync(server, "run_tests", new() { ["project"] = "Selection.Core.Tests", ["noBuild"] = true, ["force"] = true });

            Assert.StartsWith("run_tests PASSED", rebuilt, StringComparison.Ordinal);
            Assert.DoesNotContain("older than its sources", rebuilt, StringComparison.Ordinal);
            Assert.Contains("WARNING noBuild=true ran a binary older than its sources: Selection.Core.Tests", unbuilt, StringComparison.Ordinal);
            Assert.Contains("Adder.cs", unbuilt, StringComparison.Ordinal);
            Assert.Equal(2, unbuilt.Split("older than its sources", StringSplitOptions.None).Length);
        }
        finally
        {
            await server.StopAsync();
            await FixtureFile.RestoreAsync(adder, original, written);
        }
    }

    [Fact]
    public async Task RunTests_WhenABatchsOwnBuildCannotFinish_NamesTheProjectAndNeverOffersNoBuild()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests", "Selection.Other.Tests" },
                ["timeoutSeconds"] = 1,
                ["properties"] = new[] { "TerseStallBuild=true" },
            });

            Assert.DoesNotContain("run_tests PASSED", text, StringComparison.Ordinal);
            Assert.Contains("timed out, so no project ran", text, StringComparison.Ordinal);
            Assert.Contains("raise timeoutSeconds", text, StringComparison.Ordinal);
            Assert.DoesNotContain("noBuild=true", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ASecondRunIssuedWhileOneIsStillInFlight_NamesTheRunThisProcessStarted_InsteadOfBuildingIntoItsLocks()
    {
        var server = await StartAsync();

        try
        {
            var collided = string.Empty;

            for (var attempt = 0; attempt < 3 && !collided.Contains("RunInFlight", StringComparison.Ordinal); attempt++)
            {
                var stalling = CallAsync(server, "run_tests", new()
                {
                    ["projects"] = new[] { "Selection.Core.Tests", "Selection.Other.Tests" },
                    ["timeoutSeconds"] = 10,
                    ["properties"] = new[] { "TerseStallBuild=true" },
                });

                collided = await CollidedAsync(server, stalling);

                await stalling;
            }

            Assert.Contains("RunInFlight", collided, StringComparison.Ordinal);
            Assert.Contains("is already running", collided, StringComparison.Ordinal);
            Assert.Contains("queued behind it for its whole 1s timeoutSeconds", collided, StringComparison.Ordinal);
            Assert.Contains("remedy:", collided, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static async Task<string> CollidedAsync(TerseServerProcess server, Task<string> running)
    {
        for (var attempt = 0; attempt < 60 && !running.IsCompleted; attempt++)
        {
            var text = await CallAsync(server, "build", new() { ["timeoutSeconds"] = 1 });

            if (text.Contains("RunInFlight", StringComparison.Ordinal))
                return text;

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return "the first run answered before a second call could collide with it: " + await running;
    }

    [Fact]
    public async Task RunTests_WithTheSameProjectTwiceInABatch_IsRefusedInsteadOfRacingTheAssemblyAgainstItself()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests", "Selection.Core.Tests" },
                ["timeoutSeconds"] = 600,
            });

            Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
            Assert.Contains("Selection.Core.Tests.csproj twice", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_OverASolution_RunsEachTestProjectAsItsOwnInvocationInsteadOfOneSolutionWideRun()
    {
        var server = await StartAsync();

        try
        {
            var single = await CallAsync(server, "run_tests", new() { ["verbose"] = true, ["parallel"] = 1, ["timeoutSeconds"] = 600 });

            await CallAsync(server, "load_workspace", new()
            {
                ["path"] = Path.Combine(SelectionRoot, "SelectionSolution.slnx"),
                ["reload"] = true,
            });

            var expanded = await CallAsync(server, "run_tests", new() { ["verbose"] = true, ["timeoutSeconds"] = 600 });

            Assert.Contains("dotnet test", CommandLine(single), StringComparison.Ordinal);
            Assert.Contains("SelectionSolution.slnx", CommandLine(single), StringComparison.Ordinal);
            Assert.Contains("Selection.Core.Tests.dll", CommandLine(expanded), StringComparison.Ordinal);
            Assert.Contains("Selection.Other.Tests.dll", CommandLine(expanded), StringComparison.Ordinal);
            Assert.DoesNotContain("dotnet test", CommandLine(expanded), StringComparison.Ordinal);
            Assert.DoesNotContain("SelectionSolution.slnx", CommandLine(expanded), StringComparison.Ordinal);
            Assert.Contains("total=2", expanded, StringComparison.Ordinal);
            Assert.Equal(Verdict(single), Verdict(expanded));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static string CommandLine(string response) =>
            response.Split('\n').SingleOrDefault(line => line.StartsWith("command: ", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("the response carried no command line: " + response);

    [Fact]
    public async Task Build_OnceItHasRestoredInThisSession_SkipsTheRestoreOnTheNextBuild()
    {
        var server = await StartAsync();

        try
        {
            var first = await CallAsync(server, "build", new() { ["verbose"] = true });
            var second = await CallAsync(server, "build", new() { ["verbose"] = true });

            Assert.DoesNotContain("--no-restore", CommandLine(first), StringComparison.Ordinal);
            Assert.Contains("--no-restore", CommandLine(second), StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ListProjects_WithProperties_AnswersEachProjectsOwnEvaluatedValue()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "list_projects", new() { ["properties"] = "IsPackable,TargetFramework" });

            Assert.Contains("3 projects", text, StringComparison.Ordinal);
            Assert.Contains("Selection.Core  C#", text, StringComparison.Ordinal);
            Assert.Contains("IsPackable=true", text, StringComparison.Ordinal);
            Assert.Contains("IsPackable=false", text, StringComparison.Ordinal);
            Assert.Contains("TargetFramework=net11.0", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_WithAFilterAndNoProject_NamesTheOnlyProjectThatMatchedSoTheNextRunCanBeScoped()
    {
        var server = await StartAsync();

        try
        {
            Assert.Contains("build ok", await CallAsync(server, "build", []), StringComparison.Ordinal);
            await CallAsync(server, "load_workspace", new()
            {
                ["path"] = Path.Combine(SelectionRoot, "SelectionSolution.slnx"),
                ["reload"] = true,
            });

            var filtered = await CallAsync(server, "run_tests", new() { ["test"] = "AdderTests", ["timeoutSeconds"] = 600 });
            var scoped = await CallAsync(server, "run_tests", new() { ["test"] = "AdderTests", ["project"] = "Selection.Core.Tests", ["timeoutSeconds"] = 600 });
            var everywhere = await CallAsync(server, "run_tests", new() { ["test"] = "Selection.", ["timeoutSeconds"] = 600 });

            Assert.Contains("total=1", filtered, StringComparison.Ordinal);
            Assert.Contains("NOTE the filter matched tests in 1 of 2 test projects", filtered, StringComparison.Ordinal);
            Assert.Contains("pass project=\"Selection.Core.Tests\" to build and run only that one", filtered, StringComparison.Ordinal);
            Assert.Contains("total=1", scoped, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTE the filter matched", scoped, StringComparison.Ordinal);
            Assert.Contains("total=2", everywhere, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTE the filter matched", everywhere, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private const string DetachedPrefix = "run_tests DETACHED id=";

    private static string Id(string started) => started[DetachedPrefix.Length..started.IndexOf('\n', StringComparison.Ordinal)];

    private static async Task<string> FinishedAsync(TerseServerProcess server, string id)
    {
        for (var attempt = 0; attempt < 600; attempt++)
        {
            var text = await CallAsync(server, "run_tests", new() { ["status"] = id });

            if (!text.StartsWith("run_tests RUNNING", StringComparison.Ordinal))
                return text;

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }

        return "the detached run " + id + " was still RUNNING after 300 s";
    }

    [Fact]
    public async Task RunTests_Detached_AnswersAnIdAtOnce_AndStatusReturnsTheFinishedVerdict()
    {
        var root = IsolatedSelectionCopy();

        try
        {
            var server = await StartAsync(root);

            try
            {
                var started = await CallAsync(server, "run_tests", new() { ["projects"] = new[] { "Selection.Core.Tests" }, ["detach"] = true });

                Assert.StartsWith(DetachedPrefix, started, StringComparison.Ordinal);
                Assert.StartsWith("run_tests PASSED", await FinishedAsync(server, Id(started)), StringComparison.Ordinal);
            }
            finally
            {
                await server.StopAsync();
            }
        }
        finally
        {
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task RunTests_StatusOfADetachedRunStillBuilding_AnswersRunningAndItsAge()
    {
        var server = await StartAsync();

        try
        {
            var started = await CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests" },
                ["timeoutSeconds"] = 10,
                ["properties"] = new[] { "TerseStallBuild=true" },
                ["detach"] = true,
            });
            var id = Id(started);

            Assert.StartsWith("run_tests RUNNING id=" + id + " ", await CallAsync(server, "run_tests", new() { ["status"] = id }), StringComparison.Ordinal);
            Assert.DoesNotContain("run_tests RUNNING", await FinishedAsync(server, id), StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_DetachedThenStatusWithWaitSeconds_AnswersTheVerdictInOneCall_AndTheDetachedAnswerSaysNothingNotifies()
    {
        var server = await StartAsync();

        try
        {
            var started = await CallAsync(server, "run_tests", new() { ["projects"] = new[] { "Selection.Core.Tests" }, ["detach"] = true });
            var verdict = await CallAsync(server, "run_tests", new() { ["status"] = Id(started), ["waitSeconds"] = 600 });

            Assert.Contains("no notification arrives", started, StringComparison.Ordinal);
            Assert.Contains("waitSeconds=", started, StringComparison.Ordinal);
            Assert.StartsWith("run_tests PASSED", verdict, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_StatusOfAnUnknownId_IsRefusedWithARemedy()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "run_tests", new() { ["status"] = "t999" });

            Assert.StartsWith("ERROR RunNotFound", text, StringComparison.Ordinal);
            Assert.Contains("'t999'", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidArgument", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_WaitSecondsWithoutStatus_IsRefusedNamingStatusInsteadOfStartingARun()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "run_tests", new() { ["projects"] = new[] { "Selection.Core.Tests" }, ["waitSeconds"] = 5 });

            Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
            Assert.Contains("no status= was passed", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task Build_WithTimeoutSeconds_StopsAtThatBudgetAndSaysSo()
    {
        var server = await StartAsync();

        try
        {
            var text = await CallAsync(server, "build", new()
            {
                ["timeoutSeconds"] = 2,
                ["properties"] = new[] { "TerseStallBuild=true" },
            });
            var start = text.IndexOf("timed out after ", StringComparison.Ordinal) + "timed out after ".Length;
            var elapsed = long.Parse(text.AsSpan(start, text.IndexOf(" ms", start, StringComparison.Ordinal) - start), CultureInfo.InvariantCulture);

            Assert.DoesNotContain("InvalidArgument", text, StringComparison.Ordinal);
            Assert.DoesNotContain("build ok", text, StringComparison.Ordinal);
            Assert.Contains("remedy: raise timeoutSeconds - it was 2, the maximum is 3600", text, StringComparison.Ordinal);
            Assert.InRange(elapsed, 1_000, 60_000);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_WhoseClientAbandonedTheCall_IsStoppedByStatusCancelAndFreesTheSolution()
    {
        var server = await StartAsync();

        try
        {
            using var abandon = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var stalling = await StalledAsync(server, () => server.CallAsync("run_tests", Stalling(), abandon.Token));

            await abandon.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stalling);

            var cancelled = await CallAsync(server, "run_tests", new() { ["status"] = "cancel" });

            Assert.Contains("run_tests", cancelled, StringComparison.Ordinal);
            Assert.DoesNotContain("nothing to cancel", cancelled, StringComparison.Ordinal);
            Assert.False(InFlight(await ProbedUntilAsync(server, inFlight: false)));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_StatusCancel_KillsTheRunWhoseCallerStoppedWaitingAndFreesTheSolution()
    {
        var server = await StartAsync();

        try
        {
            var stalling = await StalledAsync(server, () => CallAsync(server, "run_tests", Stalling()));

            var cancelled = await CallAsync(server, "run_tests", new() { ["status"] = "cancel" });

            Assert.StartsWith("CANCELLED run_tests after ", cancelled, StringComparison.Ordinal);
            Assert.EndsWith("- the solution is free", cancelled, StringComparison.Ordinal);

            var stopped = await stalling.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            Assert.False(string.IsNullOrWhiteSpace(stopped));
            Assert.DoesNotContain("run_tests PASSED", stopped, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR Internal", stopped, StringComparison.Ordinal);
            Assert.False(InFlight(await ProbeAsync(server)));
            Assert.Contains("nothing to cancel", await CallAsync(server, "run_tests", new() { ["status"] = "cancel" }), StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_OfOneProject_EndsStaleOnlyWhenAnEditMidRunTouchesAProjectItBuilds()
    {
        var root = IsolatedSelectionCopy();

        try
        {
            var server = await StartAsync(root);

            try
            {
                var outside = await EditedMidRunAsync(server, "src/Selection.Core/Adder.cs", "left + right", "right + left");
                var inside = await EditedMidRunAsync(server, "tests/Selection.Other.Tests/StandaloneTests.cs", "Assert.True(true)", "Assert.False(false)");

                Assert.DoesNotContain("STALE", outside, StringComparison.Ordinal);
                Assert.Contains("document(s) changed after this run started (", inside, StringComparison.Ordinal);
                Assert.Contains("StandaloneTests.cs) - this verdict", inside, StringComparison.Ordinal);
            }
            finally
            {
                await server.StopAsync();
            }
        }
        finally
        {
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task RunTests_WhileAFileOfAnotherLoadedSolutionIsEdited_EndsWithoutAStaleNote()
    {
        var root = IsolatedSelectionCopy();
        var other = IsolatedSelectionCopy();

        try
        {
            var server = await StartAsync(root);

            try
            {
                Assert.DoesNotContain("STALE", await EditedElsewhereMidRunAsync(server, other), StringComparison.Ordinal);
            }
            finally
            {
                await server.StopAsync();
            }
        }
        finally
        {
            TerseTempSolution.Delete(root);
            TerseTempSolution.Delete(other);
        }
    }

    private static async Task<string> EditedElsewhereMidRunAsync(TerseServerProcess server, string other)
    {
        var running = await StalledAsync(server, () => CallAsync(server, "run_tests", new()
        {
            ["project"] = "Selection.Other.Tests",
            ["timeoutSeconds"] = 40,
            ["properties"] = new[] { "TerseStallBuild=true" },
        }));

        await CallAsync(server, "load_workspace", new() { ["path"] = Path.Combine(other, "SelectionSolution.slnx"), ["name"] = "elsewhere" });

        var edit = await CallAsync(server, "edit_text", new()
        {
            ["workspace"] = "elsewhere",
            ["path"] = "tests/Selection.Other.Tests/StandaloneTests.cs",
            ["oldText"] = "Assert.True(true)",
            ["newText"] = "Assert.False(false)",
            ["allowErrors"] = true,
        });

        Assert.Contains("changedLines=1", edit, StringComparison.Ordinal);
        Assert.False(running.IsCompleted, "the run ended before the edit landed, so it proves nothing: " + edit);

        return await running;
    }

    private static async Task<string> EditedMidRunAsync(TerseServerProcess server, string path, string oldText, string newText)
    {
        var running = await StalledAsync(server, () => CallAsync(server, "run_tests", new()
        {
            ["project"] = "Selection.Other.Tests",
            ["timeoutSeconds"] = 20,
            ["properties"] = new[] { "TerseStallBuild=true" },
        }));
        var edit = await CallAsync(server, "edit_text", new()
        {
            ["path"] = path,
            ["oldText"] = oldText,
            ["newText"] = newText,
            ["allowErrors"] = true,
        });

        Assert.Contains("changedLines=1", edit, StringComparison.Ordinal);
        Assert.False(running.IsCompleted, "the run ended before the edit landed, so it proves nothing: " + edit);

        return await running;
    }

    private static Dictionary<string, object?> Stalling() => new()
    {
        ["projects"] = new[] { "Selection.Core.Tests" },
        ["timeoutSeconds"] = 300,
        ["properties"] = new[] { "TerseStallBuild=true" },
    };

    private static Task<string> ProbeAsync(TerseServerProcess server) => CallAsync(server, "clean", new() { ["dryRun"] = true });

    private static async Task<string> ProbedUntilAsync(TerseServerProcess server, bool inFlight)
    {
        var text = await ProbeAsync(server);

        for (var attempt = 0; attempt < 120 && InFlight(text) != inFlight; attempt++)
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
            text = await ProbeAsync(server);
        }

        return text;
    }

    private static async Task<Task<string>> StalledAsync(TerseServerProcess server, Func<Task<string>> start)
    {
        var answers = new List<string>(3);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var stalling = start();

            await Task.Delay(1000, TestContext.Current.CancellationToken);

            for (var probe = 0; probe < 240 && !stalling.IsCompleted; probe++)
            {
                if (InFlight(await ProbeAsync(server)))
                    return stalling;

                await Task.Delay(250, TestContext.Current.CancellationToken);
            }

            answers.Add(stalling.IsCompleted ? await stalling : "still running, never seen in flight");
        }

        throw new InvalidOperationException("the stalled run never held the solution in three attempts: " + string.Join("\n---\n", answers));
    }

    private static bool InFlight(string probe) => probe.StartsWith("ERROR RunInFlight", StringComparison.Ordinal);

    [Fact]
    public async Task RunTests_CancelledByANotificationsCancelledForItsRequestId_FreesTheSolutionWithoutStatusCancel()
    {
        var server = await StartAsync();

        try
        {
            var id = default(RequestId);

            _ = await StalledAsync(server, () => RequestedAsync(server, id = new RequestId("i775-" + Guid.NewGuid().ToString("N"))));

            await server.Client.SendNotificationAsync(
                NotificationMethods.CancelledNotification,
                new CancelledNotificationParams { RequestId = id, Reason = "I775" },
                McpJsonUtilities.DefaultOptions,
                TestContext.Current.CancellationToken);

            Assert.False(InFlight(await ProbedUntilAsync(server, inFlight: false)));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static async Task<string> RequestedAsync(TerseServerProcess server, RequestId id)
    {
        var arguments = Stalling().ToDictionary(pair => pair.Key, pair => JsonSerializer.SerializeToElement(pair.Value));
        var result = await server.Client.SendRequestAsync<CallToolRequestParams, CallToolResult>(
            RequestMethods.ToolsCall,
            new CallToolRequestParams { Name = "run_tests", Arguments = arguments },
            McpJsonUtilities.DefaultOptions,
            id,
            CancellationToken.None);

        return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    [Fact]
    public async Task ReplaceSymbolBody_ABodyOnlyEditWithADependentProject_GatesTheEditedProjectOnlyAndSaysSo()
    {
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "replace_symbol_body", new()
            {
                ["symbolId"] = "M:Selection.Core.Adder.Add(System.Int32,System.Int32)",
                ["body"] = "=> right + left;",
                ["dryRun"] = true,
            });

            Assert.DoesNotContain("ERROR", edit, StringComparison.Ordinal);
            Assert.Contains("right + left", edit, StringComparison.Ordinal);
            Assert.Contains("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ReplaceSymbol_ASignatureChangeWithADependentProject_StillGatesTheDependentAndNamesItsError()
    {
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "replace_symbol", new()
            {
                ["symbolId"] = "M:Selection.Core.Adder.Add(System.Int32,System.Int32)",
                ["declaration"] = "public static long Add(long left, long right) => left + right;",
                ["dryRun"] = true,
            });

            Assert.Contains("would be rolled back", edit, StringComparison.Ordinal);
            Assert.Contains("CS0266", edit, StringComparison.Ordinal);
            Assert.Contains("AdderProbe.cs", edit, StringComparison.Ordinal);
            Assert.DoesNotContain("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task AddMember_APublicMemberNoDependentFileNames_CompilesNoneOfThemAndSaysSo()
    {
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "add_member", new()
            {
                ["typeSymbolId"] = "T:Selection.Core.Adder",
                ["declaration"] = "public static int Untouched() => 0;",
                ["dryRun"] = true,
            });

            Assert.DoesNotContain("ERROR", edit, StringComparison.Ordinal);
            Assert.Contains("errors=0 (+0)", edit, StringComparison.Ordinal);
            Assert.Contains("gate=named documents=0", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ReplaceSymbolBody_ABodyOnlyEditThatBreaksTheEditedProject_IsStillRolledBack()
    {
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "replace_symbol_body", new()
            {
                ["symbolId"] = "M:Selection.Core.Adder.Add(System.Int32,System.Int32)",
                ["body"] = "=> left + missing;",
                ["dryRun"] = true,
            });

            Assert.Contains("would be rolled back", edit, StringComparison.Ordinal);
            Assert.Contains("CS0103", edit, StringComparison.Ordinal);
            Assert.Contains("Adder.cs", edit, StringComparison.Ordinal);
            Assert.Contains("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ReplaceSymbolBody_ABodyOnlyEditInAProjectNothingDependsOn_DoesNotSayGateProject()
    {
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "replace_symbol_body", new()
            {
                ["symbolId"] = "M:Selection.CoreTests.AdderProbe.Twice(System.Int32)",
                ["body"] = "=> Adder.Add(value, value) + 0;",
                ["dryRun"] = true,
            });

            Assert.Contains("+ 0", edit, StringComparison.Ordinal);
            Assert.DoesNotContain("would be rolled back", edit, StringComparison.Ordinal);
            Assert.DoesNotContain("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task ReplaceSymbolBody_ABodyOnlyEditApplied_AnswersTheCondensedLineWithGateProject()
    {
        var before = await File.ReadAllTextAsync(AdderPath, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(AdderPath);
        var server = await StartAsync();

        try
        {
            var edit = await CallAsync(server, "replace_symbol_body", new()
            {
                ["symbolId"] = "M:Selection.Core.Adder.Add(System.Int32,System.Int32)",
                ["body"] = "=> right + left;",
            });

            Assert.Contains("changedLines=1", edit, StringComparison.Ordinal);
            Assert.Contains("gate=project", edit, StringComparison.Ordinal);
            Assert.DoesNotContain("---", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            await FixtureFile.RestoreAsync(AdderPath, before, stamp);
        }
    }

    [Fact]
    public async Task ABuildIssuedWhileARunIsInFlight_QueuesBehindItAndThenRuns_InsteadOfAnsweringRunInFlight()
    {
        var server = await StartAsync();

        try
        {
            var stalling = await StalledAsync(server, () => CallAsync(server, "run_tests", new()
            {
                ["projects"] = new[] { "Selection.Core.Tests" },
                ["timeoutSeconds"] = 15,
                ["properties"] = new[] { "TerseStallBuild=true" },
            }));
            var queued = await CallAsync(server, "build", new() { ["timeoutSeconds"] = 300 });

            Assert.True(stalling.IsCompleted, "the queued build answered before the run it queued behind had finished: " + queued);
            Assert.DoesNotContain("RunInFlight", queued, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task EditText_ADescriptionLiteralChangeWithADependentProject_GatesTheEditedProjectOnly()
    {
        var root = IsolatedSelectionCopy();
        await File.WriteAllTextAsync(Path.Combine(root, "src", "Selection.Core", "Adder.cs"), "namespace Selection.Core;\n\npublic static class Adder\n{\n    [System.ComponentModel.Description(\"first\")]\n    public static int Add(int left, int right) => left + right;\n}\n", TestContext.Current.CancellationToken);
        var server = await StartAsync(root);

        try
        {
            var edit = await CallAsync(server, "edit_text", new()
            {
                ["path"] = "src/Selection.Core/Adder.cs",
                ["oldText"] = "\"first\"",
                ["newText"] = "\"second\"",
                ["dryRun"] = true,
            });

            Assert.DoesNotContain("ERROR", edit, StringComparison.Ordinal);
            Assert.Contains("\"second\"", edit, StringComparison.Ordinal);
            Assert.Contains("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task EditText_AnObsoleteErrorMessageChangeWithADependentCaller_StillGatesTheDependentAndNamesItsError()
    {
        var root = IsolatedSelectionCopy();
        await File.WriteAllTextAsync(Path.Combine(root, "src", "Selection.Core", "Adder.cs"), "namespace Selection.Core;\n\npublic static class Adder\n{\n    [System.Obsolete(\"first\", true)]\n    public static int Add(int left, int right) => left + right;\n}\n", TestContext.Current.CancellationToken);
        var server = await StartAsync(root);

        try
        {
            var edit = await CallAsync(server, "edit_text", new()
            {
                ["path"] = "src/Selection.Core/Adder.cs",
                ["oldText"] = "\"first\"",
                ["newText"] = "\"second\"",
                ["dryRun"] = true,
            });

            Assert.Contains("would be rolled back", edit, StringComparison.Ordinal);
            Assert.Contains("CS0619", edit, StringComparison.Ordinal);
            Assert.Contains("AdderProbe.cs", edit, StringComparison.Ordinal);
            Assert.DoesNotContain("gate=project", edit, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task SearchSymbols_ForAnExactNameOnAColdLoad_SearchesOnlyTheProjectThatDeclaresIt()
    {
        var server = await StartAsync(IsolatedSelectionCopy());

        try
        {
            await CallAsync(server, "load_workspace", new() { ["reload"] = true });

            var found = await CallAsync(server, "search_symbols", new() { ["query"] = "StandaloneTests", ["kind"] = "class" });

            Assert.StartsWith("1 symbols", found, StringComparison.Ordinal);
            Assert.Contains("T:Selection.OtherTests.StandaloneTests", found, StringComparison.Ordinal);
            Assert.DoesNotContain("generators=", found, StringComparison.Ordinal);
            Assert.Contains("(1 more of 3 projects, 1 compiled now)", found, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task SearchSymbols_ByCamelHumpSpacedAndDottedPatternsOnAColdLoad_ListsWhatTheFullSearchListed()
    {
        var server = await StartAsync(IsolatedSelectionCopy());

        try
        {
            await CallAsync(server, "load_workspace", new() { ["reload"] = true });

            var found = await CallAsync(server, "search_symbols", new() { ["queries"] = new[] { "AdderTestz", "ATests", "TestsAdder", "adder tests", "AdTe", "Selection.OtherTests.StandaloneTests" } });

            Assert.StartsWith("2 symbols", found, StringComparison.Ordinal);
            Assert.Contains("q2,q4,q5 ", found, StringComparison.Ordinal);
            Assert.Contains("T:Selection.CoreTests.AdderTests", found, StringComparison.Ordinal);
            Assert.Contains("q6 ", found, StringComparison.Ordinal);
            Assert.Contains("T:Selection.OtherTests.StandaloneTests", found, StringComparison.Ordinal);
            Assert.DoesNotContain("q1", found, StringComparison.Ordinal);
            Assert.DoesNotContain("q3", found, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    [Fact]
    public async Task DuplicatedLiterals_InATestProject_AreReportedOnlyWhereAnOverrideNamesTheRule()
    {
        const string Repeats = "public static string[] Labels() => [\"ledger entry\", \"ledger entry\", \"ledger entry\"];";
        const string Rule = "TERSE115";
        const string Finding = "\"ledger entry\" 3 times reaches 3";
        var root = IsolatedSelectionCopy();
        var probe = Path.Combine(root, "tests", "Selection.Core.Tests", "AdderProbe.cs");
        await File.WriteAllTextAsync(
            Path.Combine(root, ".terse.json"),
            """{"policy":{"rules":{"duplicatedLiterals":{"action":"reject"}},"overrides":[{"paths":["tests/Selection.Other.Tests/"],"rules":{"duplicatedLiterals":{"action":"warn"}}}]}}""",
            TestContext.Current.CancellationToken);
        var server = await StartAsync(root);

        try
        {
            await CallAsync(server, "build", []);
            await CallAsync(server, "load_workspace", new() { ["path"] = Path.Combine(root, "SelectionSolution.slnx"), ["reload"] = true });

            var preview = await CallAsync(server, "edit_text", new()
            {
                ["path"] = "tests/Selection.Core.Tests/AdderProbe.cs",
                ["oldText"] = "    public static int Twice",
                ["newText"] = "    " + Repeats + "\n\n    public static int Twice",
                ["allowErrors"] = true,
                ["dryRun"] = true,
            });
            var quiet = await CallAsync(server, "add_member", new() { ["typeSymbolId"] = "AdderProbe", ["declaration"] = Repeats });
            var asked = await CallAsync(server, "add_member", new() { ["typeSymbolId"] = "StandaloneTests", ["declaration"] = Repeats });
            var rejected = await CallAsync(server, "add_member", new() { ["typeSymbolId"] = "Selection.Core.Adder", ["declaration"] = Repeats });
            var quietScan = await CallAsync(server, "analyze", new() { ["path"] = "tests/Selection.Core.Tests/AdderProbe.cs", ["ids"] = Rule });
            var askedScan = await CallAsync(server, "analyze", new() { ["path"] = "tests/Selection.Other.Tests/StandaloneTests.cs", ["ids"] = Rule });

            Assert.Contains("Labels()", preview, StringComparison.Ordinal);
            Assert.DoesNotContain(Rule, preview, StringComparison.Ordinal);
            Assert.DoesNotContain(Rule, quiet, StringComparison.Ordinal);
            Assert.Contains("Labels()", await File.ReadAllTextAsync(probe, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.Contains("WARNING policy  " + Rule, asked, StringComparison.Ordinal);
            Assert.Contains("override=tests/Selection.Other.Tests/", asked, StringComparison.Ordinal);
            Assert.Contains("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
            Assert.Contains(Finding, rejected, StringComparison.Ordinal);
            Assert.StartsWith("0 diagnostics", quietScan, StringComparison.Ordinal);
            Assert.Contains(Finding, askedScan, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }
}
