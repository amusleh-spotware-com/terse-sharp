using TerseSharp.Core;

namespace TerseSharp.UnitTests.Git;

public sealed class GitReferenceTests
{
    [Theory]
    [InlineData(null, "HEAD")]
    [InlineData("", "HEAD")]
    [InlineData("HEAD~3", "HEAD HEAD")]
    [InlineData("@^2", "HEAD HEAD")]
    [InlineData("main..", "HEAD main")]
    [InlineData("v1.0..origin/main~2", "HEAD v1.0 origin/main")]
    [InlineData("a...b", "HEAD a b")]
    [InlineData("^main", "HEAD main")]
    [InlineData("main:src", "HEAD main")]
    [InlineData("main^{commit}", "HEAD main")]
    public void Names_ForAReferenceMadeOfNames_ListsEachWithTheHead(string? reference, string names) =>
        Assert.Equal(names.Split(' '), GitReference.Names(reference));

    [Theory]
    [InlineData("main@{1}")]
    [InlineData("@{u}")]
    [InlineData(":/fix")]
    [InlineData(":0:file")]
    [InlineData("--all")]
    [InlineData("main side")]
    [InlineData("main-worktree/HEAD")]
    [InlineData("worktrees/other/HEAD")]
    public void Names_ForAReferenceMoreThanNamesDecide_ProvesNothing(string reference) => Assert.Null(GitReference.Names(reference));

    [Theory]
    [InlineData("1F7e", "1f")]
    [InlineData("v1.2-4-gabcdef1", "ab")]
    [InlineData("main", null)]
    [InlineData("bad", null)]
    public void AbbreviatedId_ForANameAnObjectCanAnswer_IsTheFolderOfThatObject(string name, string? folder) =>
        Assert.Equal(folder, GitReference.AbbreviatedId(name));
}
