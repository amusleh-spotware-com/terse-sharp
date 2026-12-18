using System.Globalization;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class LastTestRunTests
{
    [Fact]
    public void FollowsRed_IsTrueOnlyWhileARedRunOfTheSameTargetIsRemembered()
    {
        var runs = new LastTestRun();

        runs.Remember("C:/repo", "C:/repo/a.slnx", ["Ns.A.Fails"], solutionPath: "C:/repo/a.slnx");

        Assert.True(runs.Recall("C:/repo/a.slnx").FollowsRed("C:/repo", "C:/repo/a.slnx", default));
        Assert.False(runs.Recall("C:/repo/a.slnx").FollowsRed("C:/repo", "C:/repo/tests/A.csproj", default));

        runs.Remember("C:/repo", "C:/repo/a.slnx", [], passedTests: ["Ns.A.Fails"], solutionPath: "C:/repo/a.slnx");

        Assert.False(runs.Recall("C:/repo/a.slnx").FollowsRed("C:/repo", "C:/repo/a.slnx", default));
    }

    private const string Root = "C:\\repo";

    [Fact]
    public void Memory_BeforeAnyRun_CoversNothing()
    {
        var lastRun = new LastTestRun();

        Assert.False(lastRun.Recall(Root).Covers(Root));
    }

    [Fact]
    public void Remember_AFailedRun_KeepsTheWorkspaceTargetAndNames()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "Fixture.Trading.Tests.csproj", ["Ns.Tests.One", "Ns.Tests.Two"]);

        Assert.Equal(Root, lastRun.Recall(Root).WorkspaceRoot);
        Assert.Equal("Fixture.Trading.Tests.csproj", lastRun.Recall(Root).Target);
        Assert.Equal(["Ns.Tests.One", "Ns.Tests.Two"], lastRun.Recall(Root).FailedTests);
        Assert.True(lastRun.Recall(Root).Covers(Root));
    }

    [Fact]
    public void Covers_AnotherWorkspace_IsFalse()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "one.csproj", ["Ns.Tests.One"]);

        Assert.False(lastRun.Recall(Root).Covers("C:\\other"));
    }

    [Fact]
    public void Covers_AWorkspaceWhoseNameExtendsTheRoot_IsFalse()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "one.csproj", ["Ns.Tests.One"]);

        Assert.False(lastRun.Recall(Root).Covers("C:\\repository"));
    }

    [Fact]
    public void Remember_AGreenRunThatPassedTheRememberedFailure_LeavesNothingToRerun()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "first.csproj", ["Ns.Tests.One"]);
        lastRun.Remember(Root, "second.csproj", [], passedTests: ["Ns.Tests.One"]);

        Assert.Equal("second.csproj", lastRun.Recall(Root).Target);
        Assert.False(lastRun.Recall(Root).Covers(Root));
    }

    [Fact]
    public void Remember_MoreFailuresThanTheCap_KeepsTheFilterBounded()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "big.csproj", Enumerable.Range(0, 500).Select(index => "Ns.Tests.Case" + index.ToString(CultureInfo.InvariantCulture)));

        Assert.Equal(200, lastRun.Recall(Root).FailedTests.Length);
    }

    [Fact]
    public void Remember_AGreenRunThatNeverRanTheRememberedFailure_KeepsIt()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "all.slnx", ["Ns.Tests.One"]);
        lastRun.Remember(Root, "all.slnx", []);

        Assert.Equal(["Ns.Tests.One"], lastRun.Recall(Root).FailedTests);
        Assert.True(lastRun.Recall(Root).Covers(Root));
    }

    [Fact]
    public void After_AGreenNarrowerRunThatNeverRanTheRememberedFailures_KeepsThemUnderTheirOwnTarget()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One", "Ns.Tests.Two"]);

        var after = red.After(new TestRunMemory(Root, "one.csproj", []), ["Ns.Tests.Three"], 200);

        Assert.Equal("all.slnx", after.Target);
        Assert.Equal(["Ns.Tests.One", "Ns.Tests.Two"], after.FailedTests);
        Assert.True(after.Covers(Root));
    }

    [Fact]
    public void After_AGreenRunThatPassedOneRememberedFailure_DropsOnlyThatOne()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One", "Ns.Tests.Two"]);

        var after = red.After(new TestRunMemory(Root, "all.slnx", []), ["Ns.Tests.One"], 200);

        Assert.Equal(["Ns.Tests.Two"], after.FailedTests);
    }

    [Fact]
    public void After_AGreenRunThatPassedEveryRememberedFailure_LeavesNothingToRerun()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One"]);

        var after = red.After(new TestRunMemory(Root, "one.csproj", []), ["Ns.Tests.One", "Ns.Tests.Other"], 200);

        Assert.Equal("one.csproj", after.Target);
        Assert.False(after.Covers(Root));
    }

    [Fact]
    public void After_ARedRunOfTheSameTargetAndScope_UnionsItsFailuresWithTheOutstandingOnes()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One", "Ns.Tests.Two"], new BuildScope("Release", null, ["A=1"]));
        var next = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.Three"], new BuildScope("Release", null, ["A=1"]));

        var after = red.After(next, ["Ns.Tests.One"], 200);

        Assert.Equal(["Ns.Tests.Two", "Ns.Tests.Three"], after.FailedTests);
    }

    [Fact]
    public void After_ARedRunOfAnotherTarget_ReplacesTheList()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One"]);

        var after = red.After(new TestRunMemory(Root, "two.csproj", ["Ns.Tests.Two"]), [], 200);

        Assert.Equal("two.csproj", after.Target);
        Assert.Equal(["Ns.Tests.Two"], after.FailedTests);
    }

    [Fact]
    public void After_ARedRunUnderAnotherConfiguration_ReplacesTheList()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One"], new BuildScope("Debug", null));

        var after = red.After(new TestRunMemory(Root, "all.slnx", ["Ns.Tests.Two"], new BuildScope("Release", null)), [], 200);

        Assert.Equal(["Ns.Tests.Two"], after.FailedTests);
        Assert.Equal("Release", after.Scope.Configuration);
    }

    [Fact]
    public void After_ARunInAnotherWorkspace_ForgetsTheRememberedFailures()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One"]);

        var after = red.After(new TestRunMemory("C:\\other", "all.slnx", []), [], 200);

        Assert.Equal("C:\\other", after.WorkspaceRoot);
        Assert.False(after.Covers(Root));
    }

    [Fact]
    public void After_AUnionPastTheCap_StaysBounded()
    {
        var red = new TestRunMemory(Root, "big.slnx", [.. Enumerable.Range(0, 150).Select(index => "Ns.Tests.Old" + index.ToString(CultureInfo.InvariantCulture))]);
        var next = new TestRunMemory(Root, "big.slnx", [.. Enumerable.Range(0, 150).Select(index => "Ns.Tests.New" + index.ToString(CultureInfo.InvariantCulture))]);

        var after = red.After(next, [], 200);

        Assert.Equal(200, after.FailedTests.Length);
        Assert.Equal("Ns.Tests.Old0", after.FailedTests[0]);
    }

    [Fact]
    public void After_AGreenUnfilteredRunOfTheSameTargetThatNoLongerContainsTheFailure_ForgetsIt()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.Deleted"]);

        var after = red.After(new TestRunMemory(Root, "all.slnx", [], Unfiltered: true), ["Ns.Tests.Other"], 200);

        Assert.False(after.Covers(Root));
    }

    [Fact]
    public void After_AGreenFilteredRunOfTheSameTargetThatNeverRanTheFailure_KeepsIt()
    {
        var red = new TestRunMemory(Root, "all.slnx", ["Ns.Tests.One"]);

        var after = red.After(new TestRunMemory(Root, "all.slnx", []), ["Ns.Tests.Other"], 200);

        Assert.Equal(["Ns.Tests.One"], after.FailedTests);
    }

    [Theory]
    [InlineData(null, false, 12, true)]
    [InlineData("", false, 12, true)]
    [InlineData("FullyQualifiedName~One", false, 12, false)]
    [InlineData(null, true, 12, false)]
    [InlineData(null, false, 0, false)]
    public void Whole_IsTrueOnlyForAnUnfilteredSingleTargetRunThatReportedTests(string? filter, bool subset, int total, bool expected) =>
        Assert.Equal(expected, TestRunMemory.Whole(filter, subset ? ["a.csproj"] : default, total));

    [Fact]
    public void Remember_ARunInAnotherSolution_KeepsTheFirstSolutionsFailuresForItsRerun()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "all.slnx", ["Ns.Tests.One", "Ns.Tests.Two"], solutionPath: "C:\\repo\\all.slnx");
        lastRun.Remember("C:\\worktree", "all.slnx", [], passedTests: ["Ns.Tests.Other"], solutionPath: "C:\\worktree\\all.slnx");

        Assert.Equal(["Ns.Tests.One", "Ns.Tests.Two"], lastRun.Recall("C:\\repo\\all.slnx").FailedTests);
        Assert.True(lastRun.Recall("C:\\repo\\all.slnx").Covers(Root));
    }

    [Fact]
    public void Elsewhere_ForASolutionWithNothingRemembered_NamesTheSolutionsThatHoldFailures()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "all.slnx", ["Ns.Tests.One"], solutionPath: "C:\\repo\\all.slnx");

        Assert.False(lastRun.Recall("C:\\worktree\\all.slnx").Covers("C:\\worktree"));
        Assert.Equal(["C:\\repo\\all.slnx (1)"], lastRun.Elsewhere("C:\\worktree\\all.slnx"));
    }

    [Fact]
    public void Remember_MoreSolutionsThanTheCap_ForgetsTheOldestOnly()
    {
        var lastRun = new LastTestRun();

        for (var index = 0; index <= 16; index++)
            lastRun.Remember(Root, "all.slnx", ["Ns.Tests.One"], solutionPath: "C:\\s" + index.ToString(CultureInfo.InvariantCulture));

        Assert.False(lastRun.Recall("C:\\s0").Covers(Root));
        Assert.True(lastRun.Recall("C:\\s16").Covers(Root));
        Assert.Equal(15, lastRun.Elsewhere("C:\\s16").Length);
    }

    [Fact]
    public void Remember_ARunWhoseBuildFailed_IsReplayableWithItsFilterAndTargets()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "C:\\repo\\All.slnx", [], solutionPath: "C:\\repo\\All.slnx", unbuilt: new UnbuiltRun("FullyQualifiedName~Ns.A|FullyQualifiedName~Ns.B", ["C:\\repo\\A.Tests.csproj"]));
        var memory = lastRun.Recall("C:\\repo\\All.slnx");

        Assert.True(memory.Replayable(Root));
        Assert.False(memory.Covers(Root));
        Assert.Equal("C:\\repo\\All.slnx", memory.Target);
        Assert.Equal("FullyQualifiedName~Ns.A|FullyQualifiedName~Ns.B", memory.Unbuilt!.Filter);
        Assert.Equal(["C:\\repo\\A.Tests.csproj"], memory.Unbuilt.Targets);
    }

    [Fact]
    public void Remember_AGreenRunAfterAnUnbuiltOne_ForgetsTheReplay()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "one.csproj", [], unbuilt: new UnbuiltRun("FullyQualifiedName~Ns.A", default));
        lastRun.Remember(Root, "one.csproj", [], passedTests: ["Ns.A"]);

        Assert.False(lastRun.Recall(Root).Replayable(Root));
    }

    [Fact]
    public void Remember_AnUnbuiltRunAfterRememberedFailures_KeepsTheFailuresInsteadOfAReplay()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "one.csproj", ["Ns.Tests.One"]);
        lastRun.Remember(Root, "one.csproj", [], unbuilt: new UnbuiltRun("FullyQualifiedName~Ns.Tests.Two", default));

        Assert.Equal(["Ns.Tests.One"], lastRun.Recall(Root).FailedTests);
        Assert.False(lastRun.Recall(Root).Replayable(Root));
    }

    [Fact]
    public void Replayable_AnotherWorkspace_IsFalse()
    {
        var lastRun = new LastTestRun();

        lastRun.Remember(Root, "one.csproj", [], unbuilt: new UnbuiltRun("FullyQualifiedName~Ns.A", default));

        Assert.False(lastRun.Recall(Root).Replayable("C:\\other"));
    }
}
