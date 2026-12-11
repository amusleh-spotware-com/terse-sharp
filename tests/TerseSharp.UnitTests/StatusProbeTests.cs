using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class StatusProbeTests
{
    [Fact]
    public void Parse_ForACleanTreeWithBranchHeaders_IsConclusiveAndListsNothing() =>
        Assert.Equal(new StatusProbe(true, false, false), StatusProbe.Parse("# branch.oid 0123abcd\0# branch.head main\0"));

    [Fact]
    public void Parse_ForEmptyOutput_IsConclusiveAndListsNothing() =>
        Assert.Equal(new StatusProbe(true, false, false), StatusProbe.Parse(string.Empty));

    [Theory]
    [InlineData("1 .M N... 100644 100644 100644 aaa bbb a.md\0", true, false)]
    [InlineData("u UU N... 100644 100644 100644 100644 aaa bbb ccc c.md\0", true, false)]
    [InlineData("? b.md\0", false, true)]
    [InlineData("1 A. N... 000000 100644 100644 000 bbb a.md\0? b.md\0", true, true)]
    public void Parse_ForEachRecordKind_FlagsOnlyTheSideItBelongsTo(string porcelain, bool tracked, bool untracked) =>
        Assert.Equal(new StatusProbe(true, tracked, untracked), StatusProbe.Parse(porcelain));

    [Fact]
    public void Parse_ForARenameRecord_SkipsItsOriginalPathEvenWhenThatPathLooksLikeAnUntrackedRecord() =>
        Assert.Equal(new StatusProbe(true, true, false), StatusProbe.Parse("2 R. N... 100644 100644 100644 aaa aaa R100 new.md\0? old.md\0"));

    [Fact]
    public void Parse_ForAnUnbornBranch_IsInconclusiveSoEveryPhaseStillRuns() =>
        Assert.Equal(StatusProbe.Inconclusive, StatusProbe.Parse("# branch.oid (initial)\0# branch.head main\0? b.md\0"));
}
