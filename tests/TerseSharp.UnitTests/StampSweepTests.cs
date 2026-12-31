using System.Globalization;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class StampSweepTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-sweep");

    [Theory]
    [InlineData(StampSweep.DocumentLimit, StampSweep.DocumentLimit)]
    [InlineData(StampSweep.DocumentLimit + 1, 0)]
    public void Documents_ListsEveryFileUpToTheLimitAndNonePastIt(int files, int expected)
    {
        using var workspace = new AdhocWorkspace();

        Added(workspace, [.. Enumerable.Range(0, files).Select(index => Path.Combine(Root, "src", "File" + index.ToString(CultureInfo.InvariantCulture) + ".cs"))]);

        Assert.Equal(expected, StampSweep.Documents(workspace.CurrentSolution, Root, StampSweep.DocumentLimit).Count);
    }

    [Fact]
    public void Documents_ListsALinkedFileOnceAndNoGeneratedFile()
    {
        using var workspace = new AdhocWorkspace();
        var source = Path.Combine(Root, "src", "Order.cs");

        Added(workspace, [source, Path.Combine(Root, "src", "obj", "Debug", "Order.AssemblyInfo.cs")]);
        Added(workspace, [source]);

        Assert.Equal([source], StampSweep.Documents(workspace.CurrentSolution, Root, StampSweep.DocumentLimit));
    }

    [Fact]
    public async Task Moved_IsTrueOnlyWhenTheWriteTimeOfAFileThatExistedChanged()
    {
        var path = Path.GetTempFileName();

        try
        {
            var known = FileStamp.Of(path);

            Assert.False(StampSweep.Moved(path, known));
            Assert.False(StampSweep.Moved(path, FileStamp.Missing));

            await File.WriteAllTextAsync(path, "changed", TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(path, new DateTime(known.Ticks, DateTimeKind.Utc).AddSeconds(1));

            Assert.True(StampSweep.Moved(path, known));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Added(AdhocWorkspace workspace, string[] files)
    {
        var id = ProjectId.CreateNewId();
        var documents = files.Select(file => DocumentInfo.Create(DocumentId.CreateNewId(id), Path.GetFileName(file), filePath: file));

        workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Default, "Sweep", "Sweep", LanguageNames.CSharp, documents: documents));
    }

    [Fact]
    public async Task Changed_WhileAnotherCallRecordsAndForgetsFiles_NeverReadsAHalfCopiedSet()
    {
        var root = Path.Combine(Path.GetTempPath(), "terse-sweep-race");
        var recorded = new StampLedger(root);

        for (var index = 0; index < 200; index++)
            recorded[Path.Combine(root, $"Kept{index}.cs")] = FileStamp.Missing;

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var writing = Task.Run(() => Churn(recorded, root, stopping.Token), TestContext.Current.CancellationToken);

        for (var pass = 0; pass < 5_000; pass++)
            Assert.Empty(recorded.Moved());

        await stopping.CancelAsync();
        Assert.True(await writing > 0);
    }

    private static int Churn(StampLedger recorded, string root, CancellationToken stopping)
    {
        var rounds = 0;

        for (; !stopping.IsCancellationRequested; rounds++)
        {
            var path = Path.Combine(root, $"New{rounds % 50}.cs");

            if (rounds % 2 is 0)
                recorded[path] = FileStamp.Missing;
            else
                recorded.Remove(path);
        }

        return rounds;
    }
}
