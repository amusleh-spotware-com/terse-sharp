using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ColdOutlineTests
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Solution")]
    private static extern void SetSolution(LoadedWorkspace workspace, Solution solution);

    [Fact]
    public async Task FileAsync_WhenTheCompilationOutlastsTheWait_AnswersTheSyntaxOutlineTaggedHeuristic()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderService.cs");
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gated = DocumentInfo.Create(DocumentId.CreateNewId(document.Project.Id), "Gated.cs", loader: new GatedTextLoader(opened.Task));
        SetSolution(loaded.Workspace, loaded.Workspace.Solution.AddDocument(gated));
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;

        try
        {
            var outline = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

            Assert.True(outline.IsOk, outline.Error?.Message);
            Assert.Contains("OrderService.Submit", outline.Value!, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC parsed from syntax", outline.Value!, StringComparison.Ordinal);
        }
        finally
        {
            opened.SetResult();
        }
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
