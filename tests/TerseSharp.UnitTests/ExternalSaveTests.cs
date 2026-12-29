using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ExternalSaveTests
{
    private static readonly byte[] Accent = [0x2F, 0x2F, 0x20, 0x63, 0x61, 0x66, 0xE9, 0x0A];

    [Fact]
    public async Task SyncAsync_ForASaveThatIsNotUtf8_KeepsEveryByteAndReadsTheAccent()
    {
        using var loaded = await OpenedAsync();
        var path = loaded.Files.OrderServicePath;
        byte[] saved = [.. Accent, .. await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)];

        await SavedAsync(loaded, saved);

        Assert.Equal(saved, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.StartsWith("// caf", await HeldAsync(loaded), StringComparison.Ordinal);
        Assert.DoesNotContain('\uFFFD', await HeldAsync(loaded));
    }

    [Fact]
    public async Task SyncAsync_ForAnExternalSaveOfALoadedText_NeverMovesTheWriteTime()
    {
        using var loaded = await OpenedAsync();
        var path = loaded.Files.OrderServicePath;

        await File.AppendAllTextAsync(path, "// external\n", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        loaded.Sync.Notice(path);
        await loaded.SyncAsync(null, TestContext.Current.CancellationToken);

        Assert.EndsWith("// external\n", await HeldAsync(loaded), StringComparison.Ordinal);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task AbsorbAsync_WhenTheFileIsSavedAgainAfterTheLastCheck_KeepsTheNewerSaveAndReadsItNext()
    {
        using var loaded = await OpenedAsync();
        var path = loaded.Files.OrderServicePath;
        var original = await HeldAsync(loaded);
        var id = loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path)[0];
        var older = loaded.Workspace.Solution.WithDocumentText(id, SourceText.From(original + "// older\n"));

        Assert.True(await loaded.Workspace.AbsorbAsync(loaded.Workspace.Solution, older, () => SavedNow(path, original + "// newer\n"), TestContext.Current.CancellationToken));
        Assert.Equal(original + "// newer\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

        await loaded.SyncAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(original + "// newer\n", await HeldAsync(loaded));
    }

    [Fact]
    public async Task TryApplyAsync_AfterAnExternalSave_WritesTheEditAndUndoesToTheSavedText()
    {
        using var loaded = await OpenedAsync();
        var path = loaded.Files.OrderServicePath;
        var original = await HeldAsync(loaded);

        await SavedAsync(loaded, Encoding.UTF8.GetBytes(original + "// external\n"));

        var id = loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path)[0];
        var edited = loaded.Workspace.Solution.WithDocumentText(id, SourceText.From(original, new UTF8Encoding(false)));

        Assert.True(await loaded.Workspace.TryApplyAsync(edited, [id], TestContext.Current.CancellationToken));
        Assert.Equal(original, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(original + "// external\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_ForTheSameTextSavedInAnotherEncoding_HoldsTheNewEncoding()
    {
        using var loaded = await OpenedAsync();
        var original = await HeldAsync(loaded);

        await SavedAsync(loaded, [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(original)]);

        Assert.Equal(original, await HeldAsync(loaded));
        Assert.Equal(Encoding.Unicode.CodePage, (await loaded.Document("OrderService.cs").GetTextAsync(TestContext.Current.CancellationToken)).Encoding?.CodePage);
    }

    private static bool SavedNow(string path, string text)
    {
        File.WriteAllText(path, text);

        return true;
    }

    private static async Task<TemporaryWorkspace> OpenedAsync()
    {
        var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);

        return loaded;
    }

    private static async Task SavedAsync(TemporaryWorkspace loaded, byte[] bytes)
    {
        await File.WriteAllBytesAsync(loaded.Files.OrderServicePath, bytes, TestContext.Current.CancellationToken);
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        await loaded.SyncAsync(null, TestContext.Current.CancellationToken);
    }

    private static async Task<string> HeldAsync(TemporaryWorkspace loaded) =>
        (await loaded.Document("OrderService.cs").GetTextAsync(TestContext.Current.CancellationToken)).ToString();
}
