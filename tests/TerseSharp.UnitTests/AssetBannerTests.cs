using ModelContextProtocol.Protocol;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class AssetBannerTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("terse-asset-banner-");

    [Fact]
    public void Notice_WhenEveryAssetIsInstalled_SaysNothing() =>
        Assert.Null(AssetBanner.Notice(new AssetState(true, true, true, true)));

    [Fact]
    public void Notice_WhenTheGuardIsAbsent_NamesWhereItLookedAndTheInstallCommand()
    {
        var notice = AssetBanner.Notice(new AssetState(true, true, false, false));

        Assert.Equal(
            "WARNING guard=absent - no 'terse guard' PreToolUse hook in the user settings or the project's .claude/settings*.json, so nothing stops an agent answering with Read, Grep, cat or dotnet build; run: terse install --guard",
            notice);
    }

    [Fact]
    public void Notice_WhenTheSkillIsAbsent_NamesTheInstallCommand()
    {
        var notice = AssetBanner.Notice(new AssetState(false, false, true, true));

        Assert.Equal(
            "WARNING skill=absent - the agent has no tool guide for this server; run: terse install --skill",
            notice);
    }

    [Fact]
    public void Notice_WhenBothAreAbsent_CarriesBothLines()
    {
        var notice = AssetBanner.Notice(new AssetState(false, false, false, false))!;

        Assert.Equal(2, notice.Split('\n').Length);
        Assert.Contains("guard=absent", notice, StringComparison.Ordinal);
        Assert.Contains("skill=absent", notice, StringComparison.Ordinal);
    }

    [Fact]
    public void Notice_WhenAnAssetIsInstalledButStale_SaysNothingBecauseTheServerRewritesIt() =>
        Assert.Null(AssetBanner.Notice(new AssetState(true, false, true, false)));

    [Fact]
    public void FirstAnswerNotice_WhenTheGuardIsAbsent_RidesOnTheFirstAnswerOfAnyToolOnce()
    {
        var notice = AssetBanner.Notice(new AssetState(true, true, false, false));
        var once = 0;

        var first = AssetBanner.FirstAnswerNotice("read_text", notice, ref once);
        var second = AssetBanner.FirstAnswerNotice("get_file_outline", notice, ref once);

        Assert.StartsWith("WARNING guard=absent", first, StringComparison.Ordinal);
        Assert.Null(second);
    }

    [Fact]
    public void FirstAnswerNotice_OnAStatusTool_LeavesItToThatToolsOwnLine()
    {
        var notice = AssetBanner.Notice(new AssetState(true, true, false, false));
        var once = 0;

        Assert.Null(AssetBanner.FirstAnswerNotice("workspace_status", notice, ref once));
        Assert.NotNull(AssetBanner.FirstAnswerNotice("find_files", notice, ref once));
    }

    [Fact]
    public void FirstAnswerNotice_WhenEveryAssetIsInstalled_AddsNothing()
    {
        var once = 0;

        Assert.Null(AssetBanner.FirstAnswerNotice("read_text", AssetBanner.Notice(new AssetState(true, true, true, true)), ref once));
        Assert.Equal(0, once);
    }

    [Fact]
    public async Task ProjectGuard_WhenTheProjectSettingsRunTerseGuard_CountsTheGuardAsInstalled()
    {
        await File.WriteAllTextAsync(ProjectSettings("settings.local.json"), """{"hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"terse guard"}]}]}}""", TestContext.Current.CancellationToken);

        var state = await ProjectGuard.WithAsync(new AssetState(true, true, false, false), sandbox.FullName, TestContext.Current.CancellationToken);

        Assert.True(state.GuardInstalled);
        Assert.Null(AssetBanner.Notice(state));
    }

    [Fact]
    public async Task ProjectGuard_ForASolutionBelowTheRepositoryRoot_FindsTheGuardAtThatRootAndNamesItsSource()
    {
        await File.WriteAllTextAsync(ProjectSettings("settings.json"), """{"hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"terse guard"}]}]}}""", TestContext.Current.CancellationToken);
        sandbox.CreateSubdirectory(".git");
        var nested = sandbox.CreateSubdirectory("src").CreateSubdirectory("Api");

        var state = await ProjectGuard.WithAsync(new AssetState(true, true, false, false), nested.FullName, TestContext.Current.CancellationToken);

        Assert.Equal("project", state.GuardSource);
        Assert.False(state.NeedsInstall);
    }

    [Fact]
    public async Task ProjectGuard_NeverLooksAboveTheRepositoryRoot()
    {
        await File.WriteAllTextAsync(ProjectSettings("settings.json"), """{"hooks":{"PreToolUse":[{"hooks":[{"type":"command","command":"terse guard"}]}]}}""", TestContext.Current.CancellationToken);
        var repository = sandbox.CreateSubdirectory("other");
        repository.CreateSubdirectory(".git");

        Assert.Null(await ProjectGuard.FindAsync(repository.FullName, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProjectGuard_WhenNoProjectSettingsRunIt_KeepsTheGuardAbsent()
    {
        await File.WriteAllTextAsync(ProjectSettings("settings.json"), """{"hooks":{}}""", TestContext.Current.CancellationToken);

        var state = await ProjectGuard.WithAsync(new AssetState(true, true, false, false), sandbox.FullName, TestContext.Current.CancellationToken);

        Assert.False(state.GuardInstalled);
    }

    private string ProjectSettings(string name) => Path.Combine(Directory.CreateDirectory(Path.Combine(sandbox.FullName, ".claude")).FullName, name);

    public void Dispose() => sandbox.Delete(recursive: true);

    [Theory]
    [InlineData("ERROR CompileRegression: rolled back\nretryWith=r3", true)]
    [InlineData("src/A.cs  changedLines=2", false)]
    public void CarriesToken_ForAnAnswerEndingInARetryToken_KeepsTheNoticeOffIt(string text, bool expected) =>
        Assert.Equal(expected, AssetBanner.CarriesToken(new CallToolResult { Content = [new TextContentBlock { Text = text }] }));
}
