using TerseSharp.Core;

namespace TerseSharp.UnitTests;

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
        var turn = Settled();
        var folder = Directory.CreateDirectory(Path.Combine(outside.FullName, "rooted")).FullName;

        await File.WriteAllTextAsync(Path.Combine(folder, "other.md"), "other", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, ".git", "index"), "index", TestContext.Current.CancellationToken);
        Directory.Delete(folder, recursive: true);

        Assert.Equal(turn, ledger.Turn());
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
