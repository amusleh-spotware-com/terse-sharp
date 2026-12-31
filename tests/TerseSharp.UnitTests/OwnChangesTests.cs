using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OwnChangesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-own-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task Write_LeavesTheStampTheFileKeepsAfterItIsClosed()
    {
        for (var round = 0; round < 100; round++)
        {
            var path = Path.Combine(root, "Stamp.cs");
            using var files = await ReservedFiles.OfAsync([path], Token);

            files!.Write(path, SourceText.From(new string('x', round * 100)), Encoding.UTF8);

            Assert.Equal(FileStamp.Of(path), files.StampOf(path));
        }
    }

    [Fact]
    public async Task LandIn_WhenALaterFileCannotBeWritten_PutsTheEarlierOnesBack()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("P", LanguageNames.CSharp);
        var good = Path.Combine(root, "Good.cs");
        var bad = Path.Combine(root, "gone", "Bad.cs");
        var solution = project.AddDocument("Good.cs", SourceText.From("class Good;\n"), filePath: good).Project.AddDocument("Bad.cs", SourceText.From("class Bad;\n"), filePath: bad).Project.Solution;
        var target = solution.GetDocumentIdsWithFilePath(good).Concat(solution.GetDocumentIdsWithFilePath(bad)).Aggregate(solution, static (current, id) => current.WithDocumentText(id, SourceText.From("class Changed;\n")));
        var held = await Task.WhenAll(solution.Projects.Single().Documents.Select(document => document.GetTextAsync(Token)));
        var own = OwnChanges.Between(solution, target);

        Assert.Equal(2, held.Length);
        await File.WriteAllTextAsync(good, "class Good;\n", Token);
        using var files = await ReservedFiles.OfAsync(own!.Paths, Token);

        Assert.Throws<DirectoryNotFoundException>(() => own.LandIn(workspace, files!));
        files!.Dispose();
        Assert.Equal("class Good;\n", await File.ReadAllTextAsync(good, Token));
    }

    [Fact]
    public async Task OfAsync_WhenOneFileIsHeld_LetsGoOfTheOthers()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to write a file another program holds open");

        string[] paths = [Path.Combine(root, "Free.cs"), Path.Combine(root, "Held.cs")];

        foreach (var path in paths)
            await File.WriteAllTextAsync(path, "class Kept;\n", Token);

        await using (new FileStream(paths[1], FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Null(await ReservedFiles.OfAsync(paths, Token));

        await File.WriteAllTextAsync(paths[0], "class Written;\n", Token);
        Assert.Equal("class Written;\n", await File.ReadAllTextAsync(paths[0], Token));
    }
}
