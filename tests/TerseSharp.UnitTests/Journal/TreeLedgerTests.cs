using TerseSharp.Core;

namespace TerseSharp.UnitTests.Journal;

public sealed class TreeLedgerTests : IDisposable
{
    private readonly DirectoryInfo outside = Directory.CreateTempSubdirectory("terse-tree-");
    private readonly string root;
    private readonly string file;
    private readonly TreeLedger ledger;

    public TreeLedgerTests()
    {
        root = Directory.CreateDirectory(Path.Combine(outside.FullName, "root")).FullName;
        Directory.CreateDirectory(Path.Combine(root, "src", "deep"));
        Directory.CreateDirectory(Path.Combine(root, ".git", "modules"));
        file = Path.Combine(root, "src", "deep", "notes.md");
        File.WriteAllText(file, "one");
        ledger = new(root);
    }

    public void Dispose() => outside.Delete(recursive: true);

    [Fact]
    public void Turn_WhileNothingChanges_StaysTheSame()
    {
        var turn = Settled();

        Assert.Equal(turn, ledger.Turn());
        Assert.Equal(turn, ledger.Turn());
    }

    [Fact]
    public async Task Turn_AfterFilesOutsideTheTreeChange_StaysTheSame()
    {
        var isSame = false;

        for (var attempt = 0; attempt < 10 && !isSame; attempt++)
            isSame = await IsSameAfterAsync(Path.Combine(outside.FullName, "rooted"));

        Assert.True(isSame, "files outside the tree moved the turn every time");
    }

    private async Task<bool> IsSameAfterAsync(string folder)
    {
        var turn = Settled();

        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "other.md"), "other", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, ".git", "index"), "index", TestContext.Current.CancellationToken);
        Directory.Delete(folder, recursive: true);

        return ReferenceEquals(turn, ledger.Turn());
    }

    [Fact]
    public async Task Turn_AfterEveryKindOfChangeInTheTree_Moves()
    {
        var moved = Path.Combine(outside.FullName, "moved");
        Func<Task>[] changes =
        [
            () => File.WriteAllTextAsync(file, "two", TestContext.Current.CancellationToken),
            () => File.WriteAllTextAsync(Path.Combine(root, "new.md"), "new", TestContext.Current.CancellationToken),
            () => File.WriteAllTextAsync(Path.Combine(root, ".git", "modules", "HEAD"), "sub", TestContext.Current.CancellationToken),
            () => Ran(() => File.Move(file, file + "2")),
            () => Ran(() => File.Move(file + "2", file)),
            () => Ran(() => File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc))),
            () => Ran(() => Directory.Move(Path.Combine(root, "src"), moved)),
            () => Ran(() => Directory.Move(moved, Path.Combine(root, "src"))),
            () => Ran(() => Directory.Delete(Path.Combine(root, "src"), recursive: true)),
        ];

        foreach (var change in changes)
        {
            var turn = Settled();

            await change();

            Assert.NotEqual(turn, ledger.Turn());
        }
    }

    [Fact]
    public async Task Turn_AfterAFolderMovedInFromOutside_FollowsItsFilesToo()
    {
        var folder = Directory.CreateDirectory(Path.Combine(outside.FullName, "late")).FullName;
        var late = Path.Combine(folder, "late.md");

        await File.WriteAllTextAsync(late, "one", TestContext.Current.CancellationToken);
        Settled();
        await File.WriteAllTextAsync(late, "two", TestContext.Current.CancellationToken);
        Settled();
        Directory.Move(folder, Path.Combine(root, "late"));

        var turn = Settled();

        await File.WriteAllTextAsync(Path.Combine(root, "late", "late.md"), "three", TestContext.Current.CancellationToken);

        Assert.NotEqual(turn, ledger.Turn());
    }

    [Fact]
    public async Task Turn_WhileAWriterKeepsAFileOfTheTreeOpen_ProvesNothing()
    {
        Settled();

        await using (var open = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 0, FileOptions.Asynchronous))
        {
            await open.WriteAsync("more"u8.ToArray(), TestContext.Current.CancellationToken);

            Assert.Null(ledger.Turn());
            Assert.Null(ledger.Turn());
        }

        Assert.NotNull(ledger.Turn());
    }

    [Theory]
    [InlineData(@"\\?\D:", @"\\?\D:\", true)]
    [InlineData(@"\\?\D:", @"\\?\D:\src", true)]
    [InlineData(@"\\?\D:", @"\\?\D:\.git\objects", false)]
    [InlineData(@"\\?\D:\repo", @"\\?\D:\repo\.git\modules\a", true)]
    [InlineData(@"\\?\D:\repo", @"\\?\D:\repository", false)]
    public void Reads_ForAFolderOfTheTree_IsTrueAlsoWhenTheTreeIsADrive(string root, string folder, bool isRead)
    {
        if (JournalSupport.IsAvailable)
            Assert.Equal(isRead, TreeWatch.Reads(root, folder));
    }

    [Fact]
    public async Task Turn_OfATreeThatHoldsALinkedFolder_ProvesNothing()
    {
        Settled();

        var target = Directory.CreateDirectory(Path.Combine(outside.FullName, "target")).FullName;
        var link = Path.Combine(root, "linked");

        await JunctionAsync(link, target);

        Assert.Null(ledger.Turn());

        using var tree = new SketchedTree(root);

        Assert.True(tree.Indexes.Paths().HoldsLinks);
        Assert.Null(tree.Indexes.TreeTurn());

        Directory.Delete(link);

        using var plain = new SketchedTree(root);

        Assert.NotNull(plain.Indexes.TreeTurn());
    }

    private static async Task JunctionAsync(string link, string target)
    {
        using var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { CreateNoWindow = true, RedirectStandardOutput = true });

        Assert.NotNull(made);
        await made.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(Directory.Exists(link));
    }

    private static Task Ran(Action change)
    {
        change();

        return Task.CompletedTask;
    }

    private TreeTurn Settled()
    {
        if (!JournalSupport.IsAvailable || VolumeJournal.Of(root) is null)
            Assert.Skip("no change journal on this machine");

        var turn = ledger.Turn();

        Assert.NotNull(turn);

        return turn;
    }
}
