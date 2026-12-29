using TerseSharp.Core;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed class ResultCeilingTests
{
    [Theory]
    [InlineData(0, 200)]
    [InlineData(1200, 1200)]
    [InlineData(5000, 5000)]
    [InlineData(10_000, 10_000)]
    [InlineData(int.MaxValue, 10_000)]
    public void Cap_HonoursTheValueTheCallerPassedUpToTheCeiling(int requested, int expected) =>
        Assert.Equal(expected, NavigationTools.Cap(requested, 200));

    [Fact]
    public void Summary_CutAtTheCeiling_NamesTheCeilingAndNeverAdvisesAHigherCap() => Assert.Equal(
        "10000/12000 matches truncated - 2000 NOT shown - one answer holds at most 10000 - narrow with glob=",
        Listing(10_000, 12_000));

    [Fact]
    public void Summary_CutBelowTheCeiling_AdvisesNoCapTheServerWouldRefuse() => Assert.Equal(
        "100/12000 matches truncated - 11900 NOT shown - narrow with glob= or maxResults=10000",
        Listing(100, 12_000));

    private static string Listing(int shown, int total) =>
        new ResponseBuilder("fake_tool", string.Empty).Summary(shown, total, "matches", "glob= or maxResults=").ToString();
}
