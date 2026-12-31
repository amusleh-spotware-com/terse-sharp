using Microsoft.CodeAnalysis;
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

    [Theory]
    [InlineData(false, "\ndeleted  ")]
    [InlineData(true, "\nWARNING kept  ")]
    public async Task Undo_AfterAnEditThatCreatedAFile_DeletesItUnlessItsProjectListsItByName(bool isListed, string expected)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        if (isListed)
        {
            var project = await File.ReadAllTextAsync(loaded.Files.ProjectPath, TestContext.Current.CancellationToken);

            await File.WriteAllTextAsync(loaded.Files.ProjectPath, project.Replace("</Project>", "<PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include=\"OrderService.cs\" /></ItemGroup></Project>", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await loaded.ReloadAsync(TestContext.Current.CancellationToken);
        }

        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");
        var id = DocumentId.CreateNewId(loaded.Workspace.Solution.Projects.Single().Id);

        Assert.True(await loaded.Workspace.TryApplyAsync(
            loaded.Workspace.Solution.AddDocument(id, "Fresh.cs", SourceText.From("namespace Fixture.Trading;\n\npublic sealed class Fresh;\n"), filePath: path),
            [id],
            TestContext.Current.CancellationToken));
        Assert.True(File.Exists(path));

        var undone = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("reverted the last change" + expected, undone, StringComparison.Ordinal);
        Assert.Contains("Fresh.cs - the edit had created it", undone, StringComparison.Ordinal);
        Assert.Equal(isListed, File.Exists(path));
        Assert.Equal(isListed, loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path) is not []);
    }

    [Fact]
    public async Task Undo_AfterAnOverwriteOfAFileTheWorkspaceDoesNotHold_PutsItsTextBack()
    {
        const string Parked = "namespace Fixture.Trading;\r\n\r\npublic sealed class Parked;\r\n";

        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");

        await File.WriteAllTextAsync(path, Parked, TestContext.Current.CancellationToken);
        await CreateAsync(loaded, path);

        var undone = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("reverted the last change\nrestored  ", undone, StringComparison.Ordinal);
        Assert.Equal(Parked, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Undo_WhenTheCreatedFileIsLocked_KeepsItInTheWorkspaceToo()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to delete an open file");

        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");

        await CreateAsync(loaded, path);
        await using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var undone = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("reverted the last change\nWARNING kept  ", undone, StringComparison.Ordinal);
        Assert.NotEmpty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
    }

    [Fact]
    public async Task Undo_WhenTheReplacedFileIsLocked_CanBeRepeatedOnceItIsFree()
    {
        const string Parked = "namespace Fixture.Trading;\n\npublic sealed class Parked;\n";

        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to replace an open file");

        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");

        await File.WriteAllTextAsync(path, Parked, TestContext.Current.CancellationToken);
        await CreateAsync(loaded, path);

        await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<Exception>(() => loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("reverted the last change\nrestored  ", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(Parked, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Zed.cs")]
    [InlineData("OrderService.cs")]
    public async Task Undo_ThatStopsAfterAReplacedFileWasPutBack_CanBeRepeated(string blocked)
    {
        const string Parked = "namespace Fixture.Trading;\n\npublic sealed class Parked;\n";

        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to replace a read-only file");

        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var before = await TextOfAsync(loaded);
        string[] parked = [Path.Combine(loaded.Files.ProjectDirectory, "Note.cs"), Path.Combine(loaded.Files.ProjectDirectory, "Zed.cs")];

        foreach (var path in parked)
            await File.WriteAllTextAsync(path, Parked, TestContext.Current.CancellationToken);

        await ReplaceAsync(loaded, parked);

        var held = Path.Combine(loaded.Files.ProjectDirectory, blocked);

        File.SetAttributes(held, FileAttributes.ReadOnly);
        await Record.ExceptionAsync(() => loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
        File.SetAttributes(held, FileAttributes.Normal);

        Assert.Equal(Parked, await File.ReadAllTextAsync(parked[0], TestContext.Current.CancellationToken));
        Assert.StartsWith("reverted the last change\nrestored  ", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(Parked, await File.ReadAllTextAsync(parked[1], TestContext.Current.CancellationToken));
        Assert.Equal(before, await File.ReadAllTextAsync(Path.Combine(loaded.Files.ProjectDirectory, "OrderService.cs"), TestContext.Current.CancellationToken));
    }

    private static async Task ReplaceAsync(TemporaryWorkspace loaded, string[] paths)
    {
        var document = loaded.Document("OrderService.cs");
        var text = await document.GetTextAsync(TestContext.Current.CancellationToken);
        var updated = loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From(text + "// Edited\n", text.Encoding));
        DocumentId[] added = [.. paths.Select(_ => DocumentId.CreateNewId(document.Project.Id))];

        foreach (var (index, path) in paths.Index())
            updated = updated.AddDocument(added[index], Path.GetFileName(path), SourceText.From("namespace Fixture.Trading;\n"), filePath: path);

        Assert.True(await loaded.Workspace.TryApplyAsync(updated, [document.Id, .. added], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Undo_WhenTheEditedFileIsHeld_RevertsNothingAndCanBeRepeated()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to write a file another program holds open");

        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var before = await TextOfAsync(loaded);
        var path = await EditAsync(loaded, "// Edited\n");
        var refused = string.Empty;

        await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("another program holds a file of the last change open, so nothing was reverted", refused, StringComparison.Ordinal);
        Assert.Equal(before + "// Edited\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(before + "// Edited\n", await TextOfAsync(loaded));
        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Undo_ThatIsRefusedWhileTheHistoryIsDropped_KeepsTheFileTheEditCreated()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var created = Path.Combine(loaded.Files.ProjectDirectory, "Note.cs");
        var service = loaded.Document("OrderService.cs").FilePath!;

        await ReplaceAsync(loaded, [created]);
        await File.AppendAllTextAsync(service, "// mine\n", TestContext.Current.CancellationToken);

        var undoing = loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        loaded.Workspace.ForgetHistory("a test");

        Assert.DoesNotContain("deleted", await undoing, StringComparison.Ordinal);
        Assert.True(File.Exists(created));
        Assert.EndsWith("// mine\n", await File.ReadAllTextAsync(service, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_WhenTheEditedFileWasSavedOutsideUnreported_RevertsNothingAndKeepsTheSave()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = await EditAsync(loaded, "// Edited\n");

        await File.AppendAllTextAsync(path, "// mine\n", TestContext.Current.CancellationToken);

        var refused = await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        Assert.StartsWith("a file of the last change was saved outside meanwhile, so nothing was reverted", refused, StringComparison.Ordinal);
        Assert.EndsWith("// Edited\n// mine\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static async Task CreateAsync(TemporaryWorkspace loaded, string path)
    {
        var id = DocumentId.CreateNewId(loaded.Workspace.Solution.Projects.Single().Id);

        Assert.True(await loaded.Workspace.TryApplyAsync(
            loaded.Workspace.Solution.AddDocument(id, Path.GetFileName(path), SourceText.From("namespace Fixture.Trading;\n\npublic sealed class Fresh;\n"), filePath: path),
            [id],
            TestContext.Current.CancellationToken));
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
