using TerseSharp.Core;

namespace TerseSharp.UnitTests.Git;

public sealed class StatusPathsTests
{
    private const string Changed = "# branch.oid 0123\u00001 .M N... 100644 100644 100644 aaa bbb app/a b.md\0u UU N... 100644 100644 100644 100644 aaa bbb ccc app/c.md\0? app/new.md\0? app/x/y.md\0";

    [Fact]
    public void Changed_ForEveryKindOfTrackedEntry_NamesItLiterallyFromTheTop() =>
        Assert.Equal([":(top,literal)app/a b.md", ":(top,literal)app/c.md"], StatusPaths.Changed(Changed));

    [Fact]
    public void Changed_ForARenameOrTooManyPaths_NamesNothing()
    {
        Assert.Null(StatusPaths.Changed("2 R. N... 100644 100644 100644 aaa bbb R100 new.md\0old.md\0"));
        Assert.Null(StatusPaths.Changed(string.Concat(Enumerable.Range(0, 101).Select(static index => $"1 .M N... 1 1 1 a b {index}.md\0"))));
    }

    [Fact]
    public void Untracked_BelowAFolder_ListsThePathsFromThatFolder() =>
        Assert.Equal("new.md\nx/y.md\n", StatusPaths.Untracked(Changed, "app"));

    [Theory]
    [InlineData("? other/new.md\0")]
    [InlineData("? app/a\"b.md\0")]
    [InlineData("? app/a\tb.md\0")]
    public void Untracked_ForAPathGitWouldPrintAnotherWay_LeavesItToGit(string porcelain) => Assert.Null(StatusPaths.Untracked(porcelain, "app"));

    [Fact]
    public void Listed_ForARawListing_NamesEachPathAndSkipsTheCounts()
    {
        const string Raw = ":100644 100644 aaa bbb M\tsrc/a.cs\n:000000 100644 000 ccc A\tsrc/ b.cs\n3\t1\tsrc/a.cs\n";

        Assert.Equal([":(literal)src/a.cs", ":(literal)src/ b.cs"], StatusPaths.Listed(Raw));
        Assert.Null(StatusPaths.Listed(":100644 100644 aaa bbb M\t\"src/\\321.cs\"\n"));
        Assert.Equal("A", DiffParser.RawStatus(Raw)["src/ b.cs"]);
        Assert.Equal("src/a.cs", Assert.Single(DiffParser.NumStat(Raw)).Path);
    }
}
