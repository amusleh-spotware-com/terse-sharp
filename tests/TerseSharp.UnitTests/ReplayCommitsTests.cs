using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ReplayCommitsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-replaycommits-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Scope_ForTwoWorkspacesOfOneWorktree_IsTheirSharedOwnGitDirectory() =>
        Assert.Equal(ReplayCommits.Scope("C:/r", "C:/r/.git", "HEAD"), ReplayCommits.Scope("C:/r/fixtures/F", "C:/r/.git", "HEAD"));

    [Fact]
    public void Scope_ForTwoLinkedWorktreesOfOneRepository_DiffersBecauseEachHasItsOwnHead() =>
        Assert.NotEqual(ReplayCommits.Scope("C:/a", "C:/r/.git/worktrees/a", "HEAD"), ReplayCommits.Scope("C:/b", "C:/r/.git/worktrees/b", "HEAD"));

    [Theory]
    [InlineData("HEAD:src")]
    [InlineData(":/fix")]
    [InlineData("main:./README.md")]
    public void Scope_ForARefNamingAPath_IsTheWorkspaceRootBecauseThePathResolvesAgainstIt(string gitRef) =>
        Assert.Equal("C:/r/fixtures/F", ReplayCommits.Scope("C:/r/fixtures/F", "C:/r/.git", gitRef));

    [Fact]
    public void Scope_WithNoGitLayout_IsTheWorkspaceRoot() =>
        Assert.Equal("C:/r", ReplayCommits.Scope("C:/r", null, "HEAD"));

    [Fact]
    public async Task ResolveAsync_ForASecondWorkspaceOfAWorktreeAlreadyResolved_AnswersTheSharedCommitWithoutSpawningGit()
    {
        var own = Path.Combine(root, ".git");
        Dictionary<string, string?> commits = [with(StringComparer.Ordinal)];

        commits[own] = "abc";

        Assert.Equal("abc", await ReplayCommits.ResolveAsync(root, own, "HEAD", commits, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResolveAsync_ForARefNamingAPath_NeverAnswersAnotherWorkspacesCommit()
    {
        var own = Path.Combine(root, ".git");
        Dictionary<string, string?> commits = [with(StringComparer.Ordinal)];

        commits[own] = "abc";

        Assert.Null(await ReplayCommits.ResolveAsync(root, own, "HEAD:terse-no-such-path", commits, TestContext.Current.CancellationToken));
    }
}
