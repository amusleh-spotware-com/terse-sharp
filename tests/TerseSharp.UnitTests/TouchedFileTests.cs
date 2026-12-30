using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class TouchedFileTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TryApplyAsync_ForAFileWhoseWriteTimeAloneMoved_Lands()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        Assert.True(await AppendedAsync(loaded, "// first\n"));
        Touch(loaded.Files.OrderServicePath);

        Assert.True(await AppendedAsync(loaded, "// second\n"));
        Assert.EndsWith("// first\n// second\n", await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryApplyAsync_ForAnOutsideSaveOfTheSameLength_RefusesAndKeepsTheSave()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        Assert.True(await AppendedAsync(loaded, "// first\n"));
        var saved = (await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token)).Replace("// first", "// other", StringComparison.Ordinal);
        await File.WriteAllTextAsync(loaded.Files.OrderServicePath, saved, Token);
        Touch(loaded.Files.OrderServicePath);

        Assert.False(await AppendedAsync(loaded, "// second\n"));
        Assert.EndsWith("// other\n", saved, StringComparison.Ordinal);
        Assert.Equal(saved, await File.ReadAllTextAsync(loaded.Files.OrderServicePath, Token));
    }

    private static void Touch(string path) => File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));

    private static async Task<bool> AppendedAsync(TemporaryWorkspace loaded, string appended)
    {
        var document = loaded.Document("OrderService.cs");
        var text = await document.GetTextAsync(Token);
        var edited = loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From(text + appended, new UTF8Encoding(false)));

        return await loaded.Workspace.TryApplyAsync(edited, [document.Id], Token);
    }
}
