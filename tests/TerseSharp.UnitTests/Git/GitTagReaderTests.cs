using TerseSharp.Server;

namespace TerseSharp.UnitTests.Git;

public sealed class GitTagReaderTests
{
    private const string Tags = "refs/tags/v2.0 abc 2026-01-01\nrefs/tags/v1.0 def 2025-01-01\n";

    [Fact]
    public void Shortened_WhenEveryNameIsUnique_DropsThePrefixGitDrops() =>
        Assert.Equal("v2.0 abc 2026-01-01\nv1.0 def 2025-01-01\n", GitTagReader.Shortened(Tags, "refs/heads/main\nrefs/tags/v2.0\n", []));

    [Theory]
    [InlineData("refs/heads/v1.0")]
    [InlineData("refs/remotes/v1.0")]
    [InlineData("refs/remotes/v1.0/HEAD")]
    [InlineData("refs/v1.0")]
    public void Shortened_WhenAnotherRefSharesAName_LeavesItToGit(string other) => Assert.Null(GitTagReader.Shortened(Tags, other + "\n", []));

    [Fact]
    public async Task ReadAsync_WithATagNamedLikeABranch_PrintsWhatGitPrints()
    {
        using var git = new ScratchGit();
        string[] arguments = ["for-each-ref", "--sort=-v:refname", "--format=%(refname:short) %(objectname:short)", "refs/tags"];

        await git.StartedAsync();
        await git.RunAsync("tag", "v1");
        await git.RunAsync("tag", "deep/v2");

        Assert.Equal(await git.RunAsync(arguments), (await GitTagReader.ReadAsync(new(git.Root, arguments), TestContext.Current.CancellationToken)).Answer.Value);

        await git.RunAsync("tag", "main");
        await git.RunAsync("update-ref", "refs/tags/HEAD", "HEAD");

        var expected = await git.RunAsync(arguments);

        Assert.Contains("tags/main ", expected, StringComparison.Ordinal);
        Assert.Equal(expected, (await GitTagReader.ReadAsync(new(git.Root, arguments), TestContext.Current.CancellationToken)).Answer.Value);
    }
}
