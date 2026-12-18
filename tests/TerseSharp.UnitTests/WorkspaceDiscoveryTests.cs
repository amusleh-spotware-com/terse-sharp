using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class WorkspaceDiscoveryTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-discovery-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task SolutionIn_ADirectoryWithOneSolution_AnswersItsFullPath()
    {
        var solution = await TouchAsync("Only.slnx");

        Assert.Equal(solution, WorkspaceDiscovery.SolutionIn(directory.FullName).Value);
    }

    [Fact]
    public async Task SolutionIn_ASolutionBesideItsFilter_AnswersTheWholeSolution()
    {
        var solution = await TouchAsync("Repo.slnx");
        await TouchAsync("Repo.slnf");

        Assert.Equal(solution, WorkspaceDiscovery.SolutionIn(directory.FullName).Value);
    }

    [Fact]
    public async Task SolutionIn_ASolutionBesideAProject_AnswersTheSolution()
    {
        var solution = await TouchAsync("Repo.sln");
        await TouchAsync("Repo.csproj");

        Assert.Equal(solution, WorkspaceDiscovery.SolutionIn(directory.FullName).Value);
    }

    [Fact]
    public async Task SolutionIn_TwoSolutions_RefusesAndNamesBothAsPathsToPass()
    {
        await TouchAsync("One.slnx");
        await TouchAsync("Two.sln");

        var error = WorkspaceDiscovery.SolutionIn(directory.FullName).Error;

        Assert.NotNull(error);
        Assert.Equal(TerseErrorCode.InvalidArgument, error.Code);
        Assert.Contains("holding 2 candidates", error.Message, StringComparison.Ordinal);
        Assert.Contains(Path.Join(directory.FullName, "One.slnx"), error.Remedy, StringComparison.Ordinal);
        Assert.Contains(Path.Join(directory.FullName, "Two.sln"), error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionIn_ADirectoryWithASolutionOnlyBelowIt_PointsAtDiscover()
    {
        directory.CreateSubdirectory("nested");
        await TouchAsync(Path.Join("nested", "Deep.slnx"));

        var error = WorkspaceDiscovery.SolutionIn(directory.FullName).Error;

        Assert.NotNull(error);
        Assert.Contains("directly in it", error.Message, StringComparison.Ordinal);
        Assert.Contains("discover=true", error.Remedy, StringComparison.Ordinal);
    }

    private async Task<string> TouchAsync(string name)
    {
        var path = Path.Join(directory.FullName, name);
        await File.WriteAllTextAsync(path, string.Empty, TestContext.Current.CancellationToken);
        return path;
    }

    [Theory]
    [InlineData(HostSystem.Windows, "xTrader.sln")]
    [InlineData(HostSystem.MacOs, "xTrader.Mac.slnx")]
    [InlineData(HostSystem.Linux, "xTrader.sln")]
    public void Ranked_ASolutionNamedForAnotherSystem_ComesAfterTheOneTheHostCanBuild(string host, string expected)
    {
        var ranked = WorkspaceDiscovery.Ranked(["xTrader.Mac.slnx", "xTrader.sln"], host);

        Assert.Equal(expected, ranked[0]);
    }

    [Fact]
    public void Ranked_AFilterBesideItsSolution_ComesAfterTheWholeSolution()
    {
        var ranked = WorkspaceDiscovery.Ranked(["Repo.slnf", "Repo.slnx"], HostSystem.Windows);

        Assert.Equal(["Repo.slnx", "Repo.slnf"], ranked);
    }

    [Fact]
    public async Task Find_ADirectoryHoldingAMacAndAWindowsSolution_AnswersTheHostsFirst()
    {
        await TouchAsync("App.Mac.slnx");
        await TouchAsync("App.Windows.slnx");
        await TouchAsync("App.Linux.slnx");

        Assert.Equal(0, HostSystem.Rank(WorkspaceDiscovery.Find(directory.FullName)[0], HostSystem.Name));
    }

    [Fact]
    public async Task DefaultAsync_ATerseJsonNamingAPathPerSystem_AnswersTheHostsEntryOverDiscovery()
    {
        await TouchAsync("App.slnx");
        var chosen = await TouchAsync("Chosen.sln");
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, ".terse.json"), "{\"workspace\":{\"path\":{\"" + HostSystem.Name + "\":\"Chosen.sln\"}}}", TestContext.Current.CancellationToken);

        Assert.Equal(chosen, await WorkspaceSetting.DefaultAsync(directory.FullName, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Configured_APathThatDoesNotExist_IsIgnored() => Assert.Null(WorkspaceSetting.Configured("{\"workspace\":{\"path\":\"Missing.sln\"}}", directory.FullName, HostSystem.Windows));

    [Fact]
    public async Task SolutionIn_ASolutionBesideItsOwnMacTwin_AnswersTheOneTheHostCanBuild()
    {
        var windows = await TouchAsync("App.sln");
        var mac = await TouchAsync("App.Mac.slnx");

        Assert.Equal(HostSystem.Name is HostSystem.MacOs ? mac : windows, WorkspaceDiscovery.SolutionIn(directory.FullName).Value);
    }

    [Theory]
    [InlineData(HostSystem.Windows, "App.sln")]
    [InlineData(HostSystem.MacOs, "App.Mac.slnx")]
    [InlineData(HostSystem.Linux, "App.sln")]
    public void HostPick_ASolutionBesideOneNamedForAnotherSystem_PicksTheOneTheHostCanBuild(string host, string expected) =>
        Assert.Equal(expected, WorkspaceDiscovery.HostPick(["App.Mac.slnx", "App.sln"], host));

    [Fact]
    public void HostPick_TwoSolutionsNamedForNoSystem_PicksNeither() =>
        Assert.Null(WorkspaceDiscovery.HostPick(["One.slnx", "Two.sln"], HostSystem.Windows));

    [Fact]
    public void HostPick_TwoSolutionsBothNamedForAnotherSystem_PicksNeither() =>
        Assert.Null(WorkspaceDiscovery.HostPick(["App.Mac.slnx", "App.Linux.slnx"], HostSystem.Windows));

    [Fact]
    public async Task HostSkippedLine_ForADirectoryTheHostRuleResolved_NamesThePickAndBothSkipped()
    {
        await TouchAsync("App.Windows.slnx");
        await TouchAsync("App.Mac.slnx");
        await TouchAsync("App.Linux.slnx");
        var picked = HostSystem.Name switch { HostSystem.Windows => "App.Windows.slnx", HostSystem.MacOs => "App.Mac.slnx", _ => "App.Linux.slnx" };

        var line = WorkspaceDiscovery.HostSkippedLine(directory.FullName);

        Assert.StartsWith("\nhost=" + HostSystem.Name + " picked=" + picked + " skipped=", line, StringComparison.Ordinal);
        Assert.Equal(2, line[(line.IndexOf("skipped=", StringComparison.Ordinal) + "skipped=".Length)..].Split(',').Length);
    }

    [Fact]
    public async Task HostSkippedLine_ForASolutionBesideItsFilter_IsEmpty()
    {
        await TouchAsync("Repo.slnx");
        await TouchAsync("Repo.slnf");

        Assert.Equal(string.Empty, WorkspaceDiscovery.HostSkippedLine(directory.FullName));
    }
}
