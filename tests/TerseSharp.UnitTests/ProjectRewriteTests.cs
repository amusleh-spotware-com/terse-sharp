using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ProjectRewriteTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("terse-rewrite-");

    private string First => Path.Combine(sandbox.FullName, "A", "A.csproj");

    private string Added => Path.Combine(sandbox.FullName, "A", "Shared", "New.cs");

    public void Dispose() => sandbox.Delete(recursive: true);

    [Theory]
    [InlineData("B/B.csproj", "B/Own.cs", true)]
    [InlineData("B/B.csproj", "A/Shared/Old.cs", false)]
    [InlineData("B/B.csproj", "A/Shared/Sub/Old.cs", false)]
    [InlineData("A/Nested/B.csproj", "A/Nested/Own.cs", true)]
    [InlineData("A/Other.csproj", "A/Own.cs", false)]
    [InlineData("A/A.csproj", "A/Own.cs", false)]
    public async Task IsComplete_OnlyWhenNoOtherProjectCouldCompileTheAddedFile(string otherProject, string otherDocument, bool complete)
    {
        using var workspace = new AdhocWorkspace();
        var adding = Project(workspace, First, Added);
        Project(workspace, Path.Combine(sandbox.FullName, otherProject), Path.Combine(sandbox.FullName, otherDocument));

        Assert.Equal(complete, await AddedCoverage.IsCompleteAsync(workspace.CurrentSolution, adding, [Path.GetFullPath(Added)], TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("../A/Shared/**/*.cs", false)]
    [InlineData("..\\A\\Shared\\*.cs", false)]
    [InlineData("../A/Other/**/*.cs", true)]
    [InlineData("../A/Shared/Listed.cs", true)]
    public async Task IsComplete_ForAProjectWhoseGlobMatchedNothingYet_ReadsTheGlob(string include, bool complete)
    {
        using var workspace = new AdhocWorkspace();
        var other = Path.Combine(sandbox.CreateSubdirectory("B").FullName, "B.csproj");
        await File.WriteAllTextAsync(other, "<Project><ItemGroup><Compile Include=\"" + include + "\" /></ItemGroup></Project>", TestContext.Current.CancellationToken);
        var adding = Project(workspace, First, Added);
        Project(workspace, other, Path.Combine(sandbox.FullName, "B", "Own.cs"));

        Assert.Equal(complete, await AddedCoverage.IsCompleteAsync(workspace.CurrentSolution, adding, [Path.GetFullPath(Added)], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task BeginRewrite_ForAProjectFileEditedSinceTheLoad_RefusesSoTheEditStillReloads()
    {
        using var sync = new WorkspaceSync(sandbox.FullName, default);
        Directory.CreateDirectory(Path.GetDirectoryName(First)!);
        await File.WriteAllTextAsync(First, "<Project />", TestContext.Current.CancellationToken);
        sync.Baseline([First], DateTime.UtcNow.AddMinutes(1));

        var clean = sync.BeginRewrite(First);
        sync.EndRewrite(First, FileStamp.Of(First));
        await File.WriteAllTextAsync(First, "<Project><!-- edited --></Project>", TestContext.Current.CancellationToken);

        Assert.True(clean);
        Assert.False(sync.BeginRewrite(First));
    }

    [Fact]
    public async Task Baseline_ForAProjectFileWrittenDuringTheLoad_RecordsNothing()
    {
        using var sync = new WorkspaceSync(sandbox.FullName, default);
        Directory.CreateDirectory(Path.GetDirectoryName(First)!);
        await File.WriteAllTextAsync(First, "<Project />", TestContext.Current.CancellationToken);

        sync.Baseline([First], DateTime.UtcNow.AddMinutes(-1));

        Assert.False(sync.BeginRewrite(First));
    }

    private static ProjectId Project(AdhocWorkspace workspace, string path, string document)
    {
        var id = ProjectId.CreateNewId();

        workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Default, Path.GetFileNameWithoutExtension(path), "assembly", LanguageNames.CSharp, Path.GetFullPath(path)));
        workspace.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(id), Path.GetFileName(document), filePath: Path.GetFullPath(document)));

        return id;
    }
}
