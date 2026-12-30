using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class MarkupForkTests : IDisposable
{
    private const string Adopted = "<p>adopted</p>\n";
    private const string Outside = "<p>saved outside</p>\n";

    private readonly string root = PathBoundary.RealPath(Directory.CreateTempSubdirectory("terse-markup-").FullName);

    [Fact]
    public async Task AdoptAsync_WhenTheFileWasSavedOutsideAfterTheWrite_HoldsTheTextAndNeverTouchesTheFile()
    {
        var project = Path.Combine(root, "Probe.csproj");
        var page = Path.Combine(root, "Page.razor");
        var stamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk.Razor\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(page, Outside, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(page, stamp);

        using var registry = new WorkspaceRegistry();

        await registry.LoadAsync(project, TestContext.Current.CancellationToken);

        var workspace = registry.All()[0];

        Assert.True(await MarkupFork.AdoptAsync(workspace, page, Adopted, TestContext.Current.CancellationToken));
        Assert.Equal(Adopted, await HeldAsync(workspace, page));
        Assert.True(workspace.DropCompilations());
        Assert.Equal(Adopted, await HeldAsync(workspace, page));
        Assert.Equal(Outside, await File.ReadAllTextAsync(page, TestContext.Current.CancellationToken));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(page));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static async Task<string> HeldAsync(LoadedWorkspace workspace, string page)
    {
        var document = workspace.Solution.Projects.SelectMany(static project => project.AdditionalDocuments).First(document => PathBoundary.SameFile(document.FilePath, page));

        return (await document.GetTextAsync(TestContext.Current.CancellationToken)).ToString();
    }
}
