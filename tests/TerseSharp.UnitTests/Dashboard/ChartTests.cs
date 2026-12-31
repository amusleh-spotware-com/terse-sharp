using TerseSharp.Dashboard.Charts;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class ChartTests
{
    [Theory]
    [InlineData(0, 4, 1)]
    [InlineData(7, 8, 2)]
    [InlineData(91_000, 100_000, 25_000)]
    [InlineData(24_000, 30_000, 10_000)]
    public void Scale_EndsOnARoundNumberAtOrAboveTheHighest(double highest, double top, double step)
    {
        var scale = ChartScale.Over(highest);

        Assert.Equal((top, step), (scale.Top, scale.Step));
        Assert.Equal(top, scale.Ticks().Last());
    }

    [Fact]
    public void Line_RunsLeftToRightWithTheHighestAtTheTop()
    {
        var scale = new ChartScale(10, 5);

        Assert.Equal("M25 100L75 0", scale.Line([0, 10]));
        Assert.Equal("M25 100L75 0L75 100L25 100Z", scale.Area([0, 10]));
        Assert.Equal("M50 100", scale.Line([-5]));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(9_999, "9,999")]
    [InlineData(20_000, "20K")]
    [InlineData(-12_345, "-12.3K")]
    [InlineData(4_560_000, "4.6M")]
    [InlineData(999_949, "999.9K")]
    [InlineData(999_950, "1M")]
    [InlineData(-999_950, "-1M")]
    [InlineData(999_950_000, "1B")]
    public void Number_IsCompactAndNeverHidesASign(double value, string expected) => Assert.Equal(expected, Show.Number(value));

    [Theory]
    [InlineData(0, "0 ms")]
    [InlineData(1_500, "1.5 s")]
    [InlineData(90_000, "1.5 min")]
    [InlineData(5_400_000, "1.5 h")]
    [InlineData(216_000_000, "2.5 days")]
    [InlineData(999, "999 ms")]
    [InlineData(59_949, "59.9 s")]
    [InlineData(59_950, "1.0 min")]
    [InlineData(3_597_000, "1.0 h")]
    [InlineData(172_620_000, "2.0 days")]
    public void Duration_TakesTheUnitAPersonWouldSay(double milliseconds, string expected) => Assert.Equal(expected, Show.Duration(milliseconds));

    [Theory]
    [InlineData(0, "0%")]
    [InlineData(0.004, "Under 1%")]
    [InlineData(0.945, "95%")]
    [InlineData(0.996, "Over 99%")]
    [InlineData(1, "100%")]
    public void Percent_NeverRoundsAPartUpToTheWholeOrDownToNothing(double share, string expected) => Assert.Equal(expected, Show.Percent(share));

    [Theory]
    [InlineData(1_023, "1023 B")]
    [InlineData(1_536, "2 KB")]
    [InlineData(1_048_063, "1023 KB")]
    [InlineData(1_048_064, "1.0 MB")]
    [InlineData(1_073_689_395, "1023.9 MB")]
    [InlineData(1_073_689_396, "1.0 GB")]
    [InlineData(2_684_354_560, "2.5 GB")]
    public void Bytes_StepToTheNextUnitBeforeTheyRoundToIt(double bytes, string expected) => Assert.Equal(expected, Show.Bytes(bytes));

    [Theory]
    [InlineData(0, "0 calls")]
    [InlineData(1, "1 call")]
    [InlineData(12_345, "12.3K calls")]
    public void Count_AgreesWithItsNumber(long count, string expected) => Assert.Equal(expected, Show.Count(count, "call", "calls"));

    [Theory]
    [InlineData("CompileRegression", "Compile regression")]
    [InlineData("ok", "ok")]
    public void Words_ReadLikeASentence(string outcome, string expected) => Assert.Equal(expected, Show.Words(outcome));

    [Theory]
    [InlineData("{\"a\":\"\u00e9 <b>\"}", "{\n  \"a\": \"\u00e9 <b>\"\n}")]
    [InlineData("{\"cut", "{\"cut")]
    public void Json_IsIndented_AndACutTextStaysAsItIs(string text, string expected) => Assert.Equal(expected, Pretty.Json(text).ReplaceLineEndings("\n"));
}
