using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ConcurrentSaveTests
{
    private const string Saved = "// saved outside\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SyncAsync_WhileAnEditOfAnotherFileLands_KeepsBothTextsAndTheNextEditBuildsOnThem()
    {
        using var loaded = await OpenedAsync();
        var other = Other(loaded);

        await SaveAsync(loaded, Saved);
        loaded.Workspace.BeforeApply = async () => Assert.True(await EditedAsync(loaded, other, "// first\n"));
        await loaded.SyncAsync(null, Token);
        loaded.Workspace.BeforeApply = null;

        Assert.EndsWith(Saved, await HeldAsync(loaded, Service(loaded)), StringComparison.Ordinal);
        Assert.True(await EditedAsync(loaded, other, "// second\n"));
        Assert.EndsWith("// first\n// second\n", await File.ReadAllTextAsync(loaded.Workspace.Solution.GetDocument(other)!.FilePath!, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_WhileAReadAbsorbsASaveOfTheSameFile_RefusesAndKeepsTheSave()
    {
        using var loaded = await OpenedAsync();
        var landed = true;

        await SaveAsync(loaded, Saved);
        loaded.Workspace.BeforeApply = async () => landed = await EditedAsync(loaded, Service(loaded), "// edit of the older text\n");
        await loaded.SyncAsync(null, Token);
        loaded.Workspace.BeforeApply = null;

        Assert.False(landed);
        Assert.EndsWith(Saved, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
        Assert.EndsWith(Saved, await HeldAsync(loaded, Service(loaded)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_WhenTheFileWasSavedOutsideWhileTheGateRan_RefusesAndReadsTheSaveNext()
    {
        using var loaded = await OpenedAsync();
        var edited = await ForkedAsync(loaded, Service(loaded), "// edit\n");

        await SaveAsync(loaded, Saved);

        Assert.False(await loaded.Workspace.TryApplyAsync(edited, [Service(loaded)], Token));
        Assert.EndsWith(Saved, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);

        await loaded.SyncAsync(null, Token);

        Assert.EndsWith(Saved, await HeldAsync(loaded, Service(loaded)), StringComparison.Ordinal);
        Assert.True(await EditedAsync(loaded, Service(loaded), "// edit\n"));
    }

    [Fact]
    public async Task TryApplyAsync_AfterAReadAbsorbedAnotherFile_KeepsTheAbsorbedText()
    {
        using var loaded = await OpenedAsync();
        var other = Other(loaded);
        var edited = await ForkedAsync(loaded, other, "// edit\n");

        await SaveAsync(loaded, Saved);
        await loaded.SyncAsync(null, Token);

        Assert.True(await loaded.Workspace.TryApplyAsync(edited, [other], Token));
        Assert.EndsWith(Saved, await HeldAsync(loaded, Service(loaded)), StringComparison.Ordinal);
        Assert.EndsWith("// edit\n", await HeldAsync(loaded, other), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_AddingAFileWhileAReadAbsorbsAnotherSave_LandsAndKeepsTheSave()
    {
        using var loaded = await OpenedAsync();
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");
        var added = loaded.Workspace.Solution.Projects.Single().AddDocument("Fresh.cs", "namespace Fixture.Trading;\n\npublic sealed class Fresh;\n", filePath: path);

        Assert.True(await AppliedAcrossASaveAsync(loaded, added.Project.Solution, [added.Id]));
        Assert.True(File.Exists(path));
        Assert.EndsWith(Saved, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
        Assert.EndsWith(Saved, await HeldAsync(loaded, Service(loaded)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_AddingAFileAndChangingTheOneAReadAbsorbs_RefusesAndKeepsTheSave()
    {
        using var loaded = await OpenedAsync();
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Fresh.cs");
        var forked = await ForkedAsync(loaded, Service(loaded), "// edit\n");
        var added = forked.Projects.Single().AddDocument("Fresh.cs", "namespace Fixture.Trading;\n\npublic sealed class Fresh;\n", filePath: path);

        Assert.False(await AppliedAcrossASaveAsync(loaded, added.Project.Solution, [Service(loaded), added.Id]));
        Assert.False(File.Exists(path));
        Assert.EndsWith(Saved, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
    }

    private static async Task<bool> AppliedAcrossASaveAsync(TemporaryWorkspace loaded, Solution edited, DocumentId[] changed)
    {
        Task<bool> applying;

        await using (await ProjectFileGate.EnterAsync([loaded.Files.ProjectPath], Token))
        {
            applying = loaded.Workspace.TryApplyAsync(edited, changed, Token);
            await SaveAsync(loaded, Saved);
            await loaded.SyncAsync(null, Token);
        }

        return await applying;
    }

    [Fact]
    public async Task TryApplyAsync_RightAfterAnUndo_LandsWithoutWaitingForTheWatcher()
    {
        using var loaded = await OpenedAsync();

        Assert.True(await EditedAsync(loaded, Service(loaded), "// first\n"));
        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(Token));
        Assert.True(await EditedAsync(loaded, Service(loaded), "// second\n"));
    }

    [Fact]
    public async Task TryApplyAsync_InASolutionTooLargeToStamp_StillKeepsASaveNoWatcherReported()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: false);
        await FillAsync(files);
        await registry.LoadAsync(files.SolutionPath, Token);
        using var lease = registry.Resolve(null, null).Value!;
        var id = lease.Workspace.Solution.GetDocumentIdsWithFilePath(files.OrderServicePath)[0];
        var text = await lease.Workspace.Solution.GetDocument(id)!.GetTextAsync(Token);
        var edited = lease.Workspace.Solution.WithDocumentText(id, SourceText.From(text + "// edit\n", new UTF8Encoding(false)));

        await File.AppendAllTextAsync(files.OrderServicePath, Saved, Token);

        Assert.False(await lease.Workspace.TryApplyAsync(edited, [id], Token));
        Assert.EndsWith(Saved, await File.ReadAllTextAsync(files.OrderServicePath, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_ForAFileUnderAnExcludedFolder_LandsOnTheSecondTryOnTopOfTheSave()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: false);
        var path = Path.Combine(files.ProjectDirectory, "artifacts", "Tool.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "namespace Fixture.Trading;\n\npublic sealed class Tool;\n", Token);
        await registry.LoadAsync(files.SolutionPath, Token);
        using var lease = registry.Resolve(null, null).Value!;
        var id = lease.Workspace.Solution.GetDocumentIdsWithFilePath(path)[0];

        Assert.True(await AppendedAsync(lease.Workspace, id, "// first\n"));
        await File.AppendAllTextAsync(path, Saved, Token);
        Assert.False(await AppendedAsync(lease.Workspace, id, "// second\n"));
        await lease.Workspace.Sync.SyncAsync(lease.Workspace, null, Token);
        Assert.True(await AppendedAsync(lease.Workspace, id, "// second\n"));
        Assert.EndsWith("// first\n" + Saved + "// second\n", await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_ForAFileDeletedOutsideThatNothingReported_NeverBringsItBack()
    {
        using var files = TemporarySolution.Create();
        using var registry = new WorkspaceRegistry(watch: false);
        await FillAsync(files);
        await registry.LoadAsync(files.SolutionPath, Token);
        using var lease = registry.Resolve(null, null).Value!;
        var id = lease.Workspace.Solution.GetDocumentIdsWithFilePath(files.OrderServicePath)[0];
        var text = await lease.Workspace.Solution.GetDocument(id)!.GetTextAsync(Token);

        File.Delete(files.OrderServicePath);

        Assert.False(await lease.Workspace.TryApplyAsync(lease.Workspace.Solution.WithDocumentText(id, SourceText.From(text + "// edit\n", new UTF8Encoding(false))), [id], Token));
        Assert.False(File.Exists(files.OrderServicePath));
    }

    private static async Task FillAsync(TemporarySolution files)
    {
        var folder = Directory.CreateDirectory(Path.Combine(files.ProjectDirectory, "Many")).FullName;

        for (var index = 0; index <= 2_000; index++)
            await File.WriteAllTextAsync(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"Many{index}.cs")), string.Create(CultureInfo.InvariantCulture, $"namespace Fixture.Many;\n\npublic sealed class Many{index};\n"), Token);
    }

    private static async Task<bool> AppendedAsync(LoadedWorkspace workspace, DocumentId id, string appended)
    {
        var text = await workspace.Solution.GetDocument(id)!.GetTextAsync(Token);

        return await workspace.TryApplyAsync(workspace.Solution.WithDocumentText(id, SourceText.From(text + appended, new UTF8Encoding(false))), [id], Token);
    }

    private static DocumentId Service(TemporaryWorkspace loaded) => loaded.Document("OrderService.cs").Id;

    private static DocumentId Other(TemporaryWorkspace loaded) => loaded.Workspace.Solution.Projects
        .Single()
        .Documents
        .First(document => document.Name is not "OrderService.cs" && string.Equals(Path.GetDirectoryName(document.FilePath), loaded.Files.ProjectDirectory, StringComparison.OrdinalIgnoreCase))
        .Id;

    private static async Task SaveAsync(TemporaryWorkspace loaded, string appended)
    {
        await File.AppendAllTextAsync(loaded.Files.OrderServicePath, appended, Token);
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
    }

    private static async Task<Solution> ForkedAsync(TemporaryWorkspace loaded, DocumentId id, string appended)
    {
        var solution = loaded.Workspace.Solution;
        var text = await solution.GetDocument(id)!.GetTextAsync(Token);

        return solution.WithDocumentText(id, SourceText.From(text + appended, new UTF8Encoding(false)));
    }

    private static async Task<bool> EditedAsync(TemporaryWorkspace loaded, DocumentId id, string appended) =>
        await loaded.Workspace.TryApplyAsync(await ForkedAsync(loaded, id, appended), [id], Token);

    private static async Task<string> HeldAsync(TemporaryWorkspace loaded, DocumentId id) =>
        (await loaded.Workspace.Solution.GetDocument(id)!.GetTextAsync(Token)).ToString();

    private static async Task<TemporaryWorkspace> OpenedAsync()
    {
        var loaded = await TemporaryWorkspace.OpenAsync(Token);

        await loaded.MaterialiseAsync(Token);

        return loaded;
    }
}
