using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(OfferMemoCollection))]
public sealed class PolicyNoticeTests
{
    private const string Policy = """{"policy":{"action":"off","overides":[],"analyzers":{"ZZ9999":"warn","ZZ1111":"warn"}}}""";

    private const string Ignored = "overides (nearest: overrides";

    private const string Unjudged = "NOTE policy  not judged: ZZ1111, ZZ9999 - no analyzer Fixture.Trading references declares them";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Notice_ForAnUnknownKey_NamesTheNearestAndLeavesTheCatalogueToWorkspaceStatus()
    {
        var notice = PolicySettings.Notice(PolicySettings.Parse("""{"policy":{"overides":[]}}""")) ?? string.Empty;

        Assert.Contains(Ignored, notice, StringComparison.Ordinal);
        Assert.EndsWith(" - workspace_status lists every known key", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("rules are", notice, StringComparison.Ordinal);
        Assert.InRange(notice.Length, 1, 200);
    }

    [Theory]
    [InlineData("""{"policy":{"rules":{"codeHealth":{"limit":"low"}}}}""", "ignored codeHealth.limit (a known key - check its value and its place) - ")]
    [InlineData("""{"policy":{"unknownSwitch":true}}""", "ignored unknownSwitch - workspace_status")]
    public void Notice_ForAKnownKeyOrOneNothingResembles_OffersNoOtherName(string policy, string expected) =>
        Assert.Contains(expected, PolicySettings.Notice(PolicySettings.Parse(policy)), StringComparison.Ordinal);

    [Fact]
    public async Task ApplyAsync_UnderAConfigWithGaps_NamesThemOncePerStateOfTheFileAndNeverSpendsThemOnARolledBackEdit()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(Token);
        var config = Path.Combine(workspace.Files.Root, TerseConfigFile.FileName);

        await File.WriteAllTextAsync(config, Policy, Token);
        PolicyCache.Forget();
        OfferMemo.Forget();
        OfferMemo.Remember(true);

        try
        {
            var refused = await AddAsync(workspace, "public int Broken() => missing;");
            var first = await AddAsync(workspace, "public int First() => 1;");
            var second = await AddAsync(workspace, "public int Second() => 2;");

            File.SetLastWriteTimeUtc(config, File.GetLastWriteTimeUtc(config).AddMinutes(1));

            var third = await AddAsync(workspace, "public int Third() => 3;");
            string?[] answers = [first.Value, second.Value, third.Value];

            Assert.False(refused.IsOk);
            Assert.Equal([true, false, true], answers.Select(static answer => answer?.Contains(Ignored, StringComparison.Ordinal)));
            Assert.Equal([true, false, true], answers.Select(static answer => answer?.Contains(Unjudged, StringComparison.Ordinal)));
        }
        finally
        {
            OfferMemo.Remember(false);
            OfferMemo.Forget();
        }
    }

    private static async Task<Result<string>> AddAsync(TemporaryWorkspace workspace, string declaration)
    {
        var project = workspace.Workspace.Solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var compilation = await project.GetCompilationAsync(Token);

        return await SymbolEditService.AddMemberAsync(
            workspace.Workspace,
            compilation!.GetTypeByMetadataName("Fixture.Trading.OrderService")!,
            declaration,
            new EditOptions("add_member", DryRun: false, AllowErrors: false),
            Token);
    }
}
