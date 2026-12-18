using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class StampMoveTests
{
    private const string Root = "C:/repo@2026-09-26T00:00:00.0000000Z";

    [Fact]
    public void Appended_WithANote_PutsItOnItsOwnLine() =>
        Assert.Equal("run_tests PASSED  passed=1\nNOTE re-ran: x", StampMove.Appended("run_tests PASSED  passed=1", "NOTE re-ran: x"));

    [Fact]
    public void Appended_ToATextEndingInANewline_DoesNotAddABlankLine() =>
        Assert.Equal("1 failures\nNOTE re-ran: x", StampMove.Appended("1 failures\n", "NOTE re-ran: x"));

    [Fact]
    public void Appended_WithoutANote_ReturnsTheTextUnchanged() =>
        Assert.Equal("build ok", StampMove.Appended("build ok", null));
}
