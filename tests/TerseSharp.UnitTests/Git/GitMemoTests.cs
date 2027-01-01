using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests.Git;

public sealed class GitMemoTests : IAsyncLifetime
{
    private readonly ScratchGit git = new();

    public async ValueTask InitializeAsync() => await git.StartedAsync();

    public ValueTask DisposeAsync()
    {
        git.Dispose();

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ReadAsync_WhileNothingChanged_AnswersWithoutAskingGitAgain()
    {
        var kept = await KeptAsync(Log(git.Root));

        Assert.Same(kept, await AskedAsync(Log(git.Root)));
        Assert.Contains(" two", kept, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("commit --quiet --allow-empty -m three")]
    [InlineData("commit --quiet --amend -m renamed")]
    [InlineData("switch --quiet --detach HEAD~1")]
    [InlineData("reset --quiet --soft HEAD~1")]
    [InlineData("config core.abbrev 12")]
    [InlineData("replace HEAD HEAD~1")]
    public async Task ReadAsync_AfterACommandThatChangesTheAnswer_AsksGitAgain(string command)
    {
        var kept = await KeptAsync(Log(git.Root));

        await git.RunAsync(command.Split(' '));

        var asked = await AskedAsync(Log(git.Root));

        Assert.NotEqual(kept, asked);
        Assert.Equal(await git.RunAsync([.. Log(git.Root).Arguments]), asked);
    }

    [Fact]
    public async Task ReadAsync_AfterPackedRefsMoveTheBranch_AsksGitAgain()
    {
        await git.RunAsync("branch", "side", "HEAD~1");
        await git.RunAsync("pack-refs", "--all");

        var question = Log(git.Root) with { Arguments = ["log", "--format=%h %s", "side"], Reference = "side" };
        var kept = await KeptAsync(question);

        await git.RunAsync("branch", "--force", "side", "HEAD");
        await git.RunAsync("pack-refs", "--all");

        Assert.Contains(" two", await AskedAsync(question), StringComparison.Ordinal);
        Assert.DoesNotContain(" two", kept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadAsync_InALinkedWorktree_FollowsItsOwnHead()
    {
        var linked = git.Beside("linked");

        await git.RunAsync("worktree", "add", "--quiet", "-b", "linked", linked);

        var kept = await KeptAsync(Log(linked));

        await git.CommittedAsync("three");
        Assert.Equal(kept, await AskedAsync(Log(linked)));

        await ScratchGit.RunInAsync(linked, "commit", "--quiet", "--allow-empty", "-m", "linked");
        Assert.Contains(" linked", await AskedAsync(Log(linked)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadAsync_ForTheTags_SeesANewAndAMovedTag()
    {
        await git.RunAsync("tag", "v1");

        var question = new GitQuestion(git.Root, ["for-each-ref", "--format=%(refname:short) %(objectname:short)", "refs/tags"]) { ListsTags = true, IdLines = string.Empty };
        var kept = await KeptAsync(question);

        await git.RunAsync("tag", "v2");
        Assert.Contains("v2 ", await AskedAsync(question), StringComparison.Ordinal);

        await git.RunAsync("tag", "--delete", "v2");
        await git.RunAsync("tag", "--force", "v1", "HEAD~1");
        Assert.NotEqual(kept, await AskedAsync(question));
    }

    [Fact]
    public async Task ReadAsync_ForTheIndex_SeesAStagedFile()
    {
        var question = new GitQuestion(git.Root, ["ls-files", "--cached"]) { ReadsIndex = true };

        Assert.Equal("notes.md\n", await KeptAsync(question));

        await git.WrittenAsync("new.md", "new");
        await git.RunAsync("add", "new.md");

        Assert.Equal("new.md\nnotes.md\n", await AskedAsync(question));
    }

    [Fact]
    public async Task ReadAsync_ForTheTreeWithNothingThatProvesIt_AsksGitEveryTime()
    {
        var question = new GitQuestion(git.Root, ["diff", "HEAD~1"]) { Reference = "HEAD~1", ReadsTree = true };

        git.Aged();
        await AskedAsync(question);
        await git.WrittenAsync("notes.md", "edited\n");

        Assert.Contains("+edited", await AskedAsync(question), StringComparison.Ordinal);
        Assert.Null(question.Turn());
    }

    [Fact]
    public async Task ReadAsync_WhenTheRepositoryMovesWhileTheQuestionIsNarrowed_KeepsNothing()
    {
        await KeptAsync(Log(git.Root));

        var narrowed = 0;
        var question = new GitQuestion(git.Root, ["log", "--format=%s", "HEAD", "--"])
        {
            Reference = "HEAD",
            IdLines = string.Empty,
            Narrowed = () =>
            {
                narrowed++;
                File.WriteAllText(Path.Combine(git.Root, ".git", "packed-refs"), "# pack-refs with: peeled fully-peeled sorted \n");
                File.SetLastWriteTimeUtc(Path.Combine(git.Root, ".git", "packed-refs"), new DateTime(2020, 1, narrowed, 0, 0, 0, DateTimeKind.Utc));

                return ["log", "--format=%s", "--max-count=1", "HEAD"];
            },
        };

        for (var round = 1; round < 5; round++)
        {
            Assert.Equal("two\n", await AskedAsync(question));
            Assert.Equal(round, narrowed);
        }
    }

    [Fact]
    public async Task ReadAsync_ForATheTreeOfASolution_KeepsTheDiffUntilAFileOfItChanges()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var root = loaded.Workspace.Root;

        loaded.Workspace.Sync.Watching();
        File.Delete(Path.Combine(root, ".git"));

        foreach (var command in new[] { "init --quiet", "config user.name t", "config user.email t@example.invalid", "config core.autocrlf false", "add --all", "commit --quiet -m one" })
            await ScratchGit.RunInAsync(root, command.Split(' '));

        var question = new GitQuestion(root, ["diff", "HEAD", "--", "."]) { Reference = "HEAD", Paths = ["."], ReadsTree = true, Tree = loaded.Workspace };

        if (question.Turn() is null)
            Assert.Skip("no change journal on this machine");

        Assert.Equal(string.Empty, await KeptAsync(question));

        foreach (var text in new[] { "// first\n", "// second\n", "// third\n" })
        {
            await File.WriteAllTextAsync(loaded.Files.OrderServicePath, text, TestContext.Current.CancellationToken);

            Assert.Contains("+" + text, await AskedAsync(question), StringComparison.Ordinal);
            Assert.Contains("+" + text, await AskedAsync(question), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("NTFS", true)]
    [InlineData("ReFS", true)]
    [InlineData("exFAT", false)]
    [InlineData("FAT32", false)]
    [InlineData(null, false)]
    public void TellOfEntriesOn_ForAFileSystemThatDatesAFolderWhenAFileArrives_IsTrue(string? format, bool tells) =>
        Assert.Equal(tells, FolderTimes.TellOfEntriesOn(format));

    private static GitQuestion Log(string root) => new(root, ["log", "--format=%h %s", "HEAD"]) { Reference = "HEAD", IdLines = string.Empty };

    private static async Task<string> AskedAsync(GitQuestion question) =>
        (await GitMemo.ReadAsync(question, TestContext.Current.CancellationToken)).Answer.Value ?? string.Empty;

    private static async Task<string> KeptAsync(GitQuestion question)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var previous = await AskedAsync(question);

        while (await AskedAsync(question) is var asked && !ReferenceEquals(asked, previous))
        {
            previous = asked;
            await Task.Delay(100, limit.Token);
        }

        return previous;
    }
}
