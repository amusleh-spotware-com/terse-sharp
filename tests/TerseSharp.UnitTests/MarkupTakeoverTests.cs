using System.Text;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class MarkupTakeoverTests
{
    private const string TargetPath = "build_metadata.AdditionalFiles.TargetPath";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SyncAsync_ForMarkupSavedOutside_HoldsTheSavedTextAndKeepsItAcrossADrop()
    {
        using var project = await RazorProject.OpenAsync(Token);
        var loaded = await project.HeldAsync(project.Page, Token);

        Assert.False(await project.SavedOutsideAsync(project.Page, RazorProject.Outside, Token));
        Assert.Equal(RazorProject.Outside, (await project.HeldAsync(project.Page, Token)).ToString());
        Assert.True(project.Workspace.DropCompilations());
        Assert.Equal(RazorProject.Outside, (await project.HeldAsync(project.Page, Token)).ToString());
        Assert.Equal(RazorProject.Loaded, loaded.ToString());
    }

    [Fact]
    public async Task SyncAsync_ForMarkupCreatedOutside_HoldsItWithTheTargetPathTheGeneratorReads()
    {
        using var project = await RazorProject.OpenAsync(Token);
        var fresh = Fresh(project);

        Assert.False(await project.SavedOutsideAsync(fresh, RazorProject.Outside, Token));
        Assert.Equal(Path.Combine("Parts #1", "Fresh.razor"), TargetPathOf(project, fresh));
        Assert.True(project.Workspace.DropCompilations());
        Assert.Equal(Path.Combine("Parts #1", "Fresh.razor"), TargetPathOf(project, fresh));
        Assert.Equal(RazorProject.Outside, (await project.HeldAsync(fresh, Token)).ToString());
    }

    [Fact]
    public async Task TryApplyAsync_AcrossMarkupCreatedMeanwhile_KeepsTheMarkup()
    {
        using var project = await RazorProject.OpenAsync(Token);
        var fresh = Fresh(project);
        var id = project.Workspace.Solution.GetDocumentIdsWithFilePath(project.Code)[0];
        var edited = project.Workspace.Solution.WithDocumentText(id, SourceText.From("namespace Probe;\n\npublic sealed class Edited;\n", new UTF8Encoding(false)));

        Assert.False(await project.SavedOutsideAsync(fresh, RazorProject.Outside, Token));
        Assert.True(await project.Workspace.TryApplyAsync(edited, [id], Token));
        Assert.Equal(RazorProject.Outside, (await project.HeldAsync(fresh, Token)).ToString());
        Assert.Equal(Path.Combine("Parts #1", "Fresh.razor"), TargetPathOf(project, fresh));
    }

    [Theory]
    [InlineData("EnableDefaultContentItems", "Content")]
    [InlineData("EnableDefaultRazorComponentItems", "RazorComponent")]
    public async Task SyncAsync_ForMarkupCreatedInAProjectThatListsItsPages_DoesNotTakeItForAPageOfTheProject(string property, string item)
    {
        using var project = await RazorProject.OpenAsync($"<PropertyGroup><{property}>false</{property}></PropertyGroup><ItemGroup><{item} Remove=\"Page.razor\" /><{item} Include=\"Page.razor\" /></ItemGroup>", Token);
        var fresh = Fresh(project);

        Assert.Equal(RazorProject.Loaded, (await project.HeldAsync(project.Page, Token)).ToString());
        Assert.False(await project.SavedOutsideAsync(fresh, RazorProject.Outside, Token));
        Assert.False(MarkupFork.Holds(project.Workspace.Solution, fresh));
    }

    [Fact]
    public async Task SyncAsync_ForMarkupDeletedOutside_AsksForAFullReload()
    {
        using var project = await RazorProject.OpenAsync(Token);

        File.Delete(project.Page);
        project.Workspace.Sync.Notice(project.Page);

        Assert.True(await project.Workspace.Sync.SyncAsync(project.Workspace, null, Token));
    }

    private static string Fresh(RazorProject project) =>
        Path.Combine(Directory.CreateDirectory(project.PathOf("Parts #1")).FullName, "Fresh.razor");

    private static string TargetPathOf(RazorProject opened, string path)
    {
        var project = opened.Workspace.Solution.Projects.Single();
        var page = project.AnalyzerOptions.AdditionalFiles.Single(file => PathBoundary.SameFile(file.Path, path));

        return project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(page).TryGetValue(TargetPath, out var encoded)
            ? Encoding.UTF8.GetString(Convert.FromBase64String(encoded))
            : string.Empty;
    }
}
