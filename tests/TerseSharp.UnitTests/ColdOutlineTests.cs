using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ColdOutlineTests
{
    [Fact]
    public async Task FileAsync_WhenTheCompilationOutlastsTheWait_AnswersTheSyntaxOutlineTaggedHeuristic()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = loaded.Document("OrderService.cs").FilePath!;
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;

        var outline = await OutlineService.FileAsync(loaded.Workspace, path, true, "short", false, TestContext.Current.CancellationToken);

        Assert.True(outline.IsOk, outline.Error?.Message);
        Assert.Contains("OrderService.Submit", outline.Value!, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC parsed from syntax", outline.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FileAsync_WhenTheCompilationIsReady_AnswersTheSemanticOutlineWithNoSyntaxNote()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderService.cs");
        await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken);
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;

        var outline = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);

        Assert.True(outline.IsOk, outline.Error?.Message);
        Assert.DoesNotContain("HEURISTIC parsed from syntax", outline.Value!, StringComparison.Ordinal);
    }
}
