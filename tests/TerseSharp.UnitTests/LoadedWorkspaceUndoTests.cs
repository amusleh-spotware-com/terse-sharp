using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class LoadedWorkspaceUndoTests
{
    [Fact]
    public async Task Undo_WithNoHistory_SaysThereIsNothingToUndo()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        Assert.Equal("nothing to undo", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Undo_AfterAnEdit_RevertsIt()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var before = await TextOfAsync(loaded);

        await EditAsync(loaded, "// Edited\n");

        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, await TextOfAsync(loaded));
    }

    [Fact]
    public async Task Undo_AfterAnExternalChangeToASnapshotPath_RefusesAndNamesThePath()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = await EditAsync(loaded, "// Edited\n");

        loaded.Workspace.DropSnapshots([path]);

        var message = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.Contains("nothing to undo", message, StringComparison.Ordinal);
        Assert.Contains("1 snapshot(s)", message, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DropSnapshots_ForAnUnrelatedPath_KeepsTheHistory()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await EditAsync(loaded, "// Edited\n");
        loaded.Workspace.DropSnapshots([Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs")]);

        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DropSnapshots_ForAnEarlierSnapshotPath_DropsEverythingAboveItToo()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = await EditAsync(loaded, "// First\n");

        await EditAsync(loaded, "// Second\n");
        loaded.Workspace.DropSnapshots([path]);

        Assert.Contains("2 snapshot(s)", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_AfterAReload_ReportsTheClearedStackWithoutThrowing()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await EditAsync(loaded, "// Edited\n");
        await loaded.ReloadAsync(TestContext.Current.CancellationToken);

        var message = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.Contains("nothing to undo", message, StringComparison.Ordinal);
        Assert.Contains("the workspace reloaded", message, StringComparison.Ordinal);
    }

    private static async Task<string> EditAsync(TemporaryWorkspace loaded, string addition)
    {
        var document = loaded.Document("OrderService.cs");
        var text = await document.GetTextAsync(TestContext.Current.CancellationToken);
        var updated = loaded.Workspace.Solution.WithDocumentText(
            document.Id,
            SourceText.From(text.ToString() + addition, text.Encoding));

        Assert.True(await loaded.Workspace.TryApplyAsync(
            updated,
            [document.Id],
            TestContext.Current.CancellationToken));

        return document.FilePath!;
    }

    private static async Task<string> TextOfAsync(TemporaryWorkspace loaded)
    {
        var text = await loaded.Document("OrderService.cs").GetTextAsync(TestContext.Current.CancellationToken);

        return text.ToString();
    }

    [Fact]
    public async Task Undo_AfterTheServersOwnUnloadAndReloadForALockedBuild_StillRevertsTheEdit()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var before = await TextOfAsync(loaded);

        await EditAsync(loaded, "// Edited\n");
        await loaded.SuspendAsync(_ => { }, TestContext.Current.CancellationToken);

        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, await TextOfAsync(loaded));
    }

    [Fact]
    public async Task Resolve_WhileABuildHasTheWorkspaceUnloaded_SaysSoAndSteersAwayFromLoadWorkspace()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        TerseError? refusal = null;

        await loaded.SuspendAsync(registry => refusal = registry.Resolve(null, null).Error, TestContext.Current.CancellationToken);

        Assert.NotNull(refusal);
        Assert.Contains("is unloaded while a build or test run releases its MSBuild file locks", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("do NOT call load_workspace", refusal.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resolve_AfterARunSettledWithoutReloading_SteersBackToLoadWorkspace()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        TerseError? refusal = null;

        await loaded.SuspendAsync(
            registry =>
            {
                registry.Settled(loaded.Files.SolutionPath);
                refusal = registry.Resolve(null, null).Error;
            },
            TestContext.Current.CancellationToken);

        Assert.NotNull(refusal);
        Assert.Equal("no workspace is loaded", refusal.Message);
        Assert.Contains("call load_workspace", refusal.Remedy, StringComparison.Ordinal);
    }
}
