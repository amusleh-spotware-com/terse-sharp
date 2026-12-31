using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class DeletedFileUndoTests
{
    private const string Mark = "// Edited\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Undo_AfterACompiledFileWasDeleted_BringsBackItsBytesAndItsDocument()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");
        var before = await File.ReadAllBytesAsync(path, Token);
        var text = (await loaded.Document("Awkward.cs").GetTextAsync(Token)).ToString();

        Assert.Equal("write_text deleted  " + path, await DeletedAsync(loaded, path));
        Assert.False(File.Exists(path));
        Assert.Empty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        await loaded.SyncAsync(path, Token);

        var undone = await loaded.Workspace.UndoAsync(Token);

        Assert.StartsWith("reverted the last change\nrestored  ", undone, StringComparison.Ordinal);
        Assert.EndsWith("Awkward.cs - it had been deleted", undone, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(path, Token));
        Assert.Equal(text, (await loaded.Document("Awkward.cs").GetTextAsync(Token)).ToString());
        Assert.False(await loaded.SyncAsync(path, Token));
        Assert.Equal("nothing to undo", await loaded.Workspace.UndoAsync(Token));
    }

    [Fact]
    public async Task Delete_OfAFileTwoProjectsCompile_DropsBothDocumentsAndUndoBringsBothBack()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");
        var twin = Directory.CreateDirectory(Path.Combine(loaded.Files.Root, "src", "Twin")).FullName;

        await File.WriteAllTextAsync(Path.Combine(twin, "Twin.csproj"), """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><Compile Include="../Fixture.Trading/Awkward.cs" /></ItemGroup></Project>""", Token);
        await File.WriteAllTextAsync(loaded.Files.SolutionPath, """<Solution><Project Path="src/Fixture.Trading/Fixture.Trading.csproj" /><Project Path="src/Twin/Twin.csproj" /></Solution>""", Token);
        await loaded.ReloadAsync(Token);
        Assert.Equal(2, loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path).Length);

        await DeletedAsync(loaded, path);

        Assert.Empty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        Assert.StartsWith("reverted the last change\nrestored  ", await loaded.Workspace.UndoAsync(Token), StringComparison.Ordinal);
        Assert.Equal(2, loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path).Length);
    }

    [Fact]
    public async Task Undo_WhenAnotherFileIsAtThePath_KeepsItAndRevertsNothingUntilItIsMoved()
    {
        const string Other = "namespace Fixture.Trading;\n\npublic sealed class Other;\n";

        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");

        await EditedAsync(loaded);
        await DeletedAsync(loaded, path);
        await File.WriteAllTextAsync(path, Other, Token);

        Assert.StartsWith("nothing was reverted - the last change deleted ", await loaded.Workspace.UndoAsync(Token), StringComparison.Ordinal);
        Assert.Equal(Other, await File.ReadAllTextAsync(path, Token));
        Assert.EndsWith(Mark, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);

        File.Delete(path);

        Assert.StartsWith("reverted the last change\nrestored  ", await loaded.Workspace.UndoAsync(Token), StringComparison.Ordinal);
        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(Token));
    }

    [Theory]
    [InlineData(false, "  over 1 MB  undo_last_change cannot bring it back")]
    [InlineData(true, "  directory  files=1  undo_last_change cannot bring it back")]
    public async Task Undo_AfterADeleteItCannotRestore_SaysSoAndLeavesTheOlderEdit(bool isTree, string expected)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var folder = Directory.CreateDirectory(Path.Combine(loaded.Files.Root, "parked")).FullName;
        var large = Path.Combine(folder, "large.bin");

        await File.WriteAllBytesAsync(large, new byte[(1024 * 1024) + 1], Token);
        await EditedAsync(loaded);

        Assert.EndsWith(expected, await DeletedAsync(loaded, isTree ? folder : large), StringComparison.Ordinal);
        Assert.StartsWith("nothing to undo - write_text deleted parked", await loaded.Workspace.UndoAsync(Token), StringComparison.Ordinal);
        Assert.EndsWith(Mark, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_AfterAFolderAndAFileNoProjectCompilesWereDeleted_BringsBothBackInTurn()
    {
        byte[] content = [0, 255, 13, 10, 7];

        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var folder = Directory.CreateDirectory(Path.Combine(loaded.Files.Root, "parked")).FullName;
        var path = Path.Combine(folder, "small.bin");

        await File.WriteAllBytesAsync(path, content, Token);
        await DeletedAsync(loaded, path);
        await DeletedAsync(loaded, folder);
        Assert.False(Directory.Exists(folder));

        await loaded.Workspace.UndoAsync(Token);
        Assert.True(Directory.Exists(folder));
        Assert.False(File.Exists(path));

        await loaded.Workspace.UndoAsync(Token);
        Assert.Equal(content, await File.ReadAllBytesAsync(path, Token));
    }

    [Fact]
    public async Task Undo_AfterADeleteAndTheServersOwnReload_BringsTheFileBackAndLeavesTheOlderEdit()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");
        var before = await File.ReadAllBytesAsync(path, Token);

        await EditedAsync(loaded);
        await DeletedAsync(loaded, path);
        await loaded.SuspendAsync(_ => { }, Token);

        Assert.StartsWith("reverted the last change\nrestored  ", await loaded.Workspace.UndoAsync(Token), StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(path, Token));
        Assert.EndsWith(Mark, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
        Assert.True(await loaded.SyncAsync(null, Token));
    }

    [Fact]
    public async Task Delete_WhenTheFileCannotGo_KeepsItsDocumentAndTheOlderEdit()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to delete an open file");

        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");

        await EditedAsync(loaded);
        await using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        var refused = await FileService.DeleteAsync(loaded.Workspace, path, dryRun: false, force: true, recursive: false, Token);

        Assert.Contains("Awkward.cs was not deleted: ", refused.Error!.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(path));
        Assert.NotEmpty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        Assert.EndsWith(Mark, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
    }

    private static async Task<string?> DeletedAsync(TemporaryWorkspace loaded, string path) =>
        (await FileService.DeleteAsync(loaded.Workspace, path, dryRun: false, force: true, recursive: Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any(), Token)).Value;

    [Fact]
    public async Task PutBackAsync_OfAnExecutableFile_KeepsItsMode()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no file mode");

            return;
        }

        const UnixFileMode Executable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead;
        var script = Path.Combine(Directory.CreateTempSubdirectory("terse-mode-").FullName, "run.sh");

        await File.WriteAllTextAsync(script, "exit 0\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(script, Executable);

        var deleted = await DeletedFile.ReadAsync(script, TestContext.Current.CancellationToken);

        Assert.NotNull(deleted);
        File.Delete(script);
        await deleted.PutBackAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Executable, File.GetUnixFileMode(script));
    }

    private static async Task EditedAsync(TemporaryWorkspace loaded)
    {
        var document = loaded.Document("OrderService.cs");
        var text = await document.GetTextAsync(Token);

        Assert.True(await loaded.Workspace.TryApplyAsync(loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From(text + Mark, text.Encoding)), [document.Id], Token));
    }
}
