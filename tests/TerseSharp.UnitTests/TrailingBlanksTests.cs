using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class TrailingBlanksTests
{
    [Theory]
    [InlineData("head\none two three \nfour five\nsix\n", "two three\nfour five\nsix", "line 2 of the file ends in 1 trailing whitespace character(s), line 1 of the anchor in 0")]
    [InlineData("one two three\r\nfour five\r\nsix\r\n", "two three\nfour five  \nsix", "line 2 of the file ends in 0 trailing whitespace character(s), line 2 of the anchor in 2")]
    public void Remedy_ForAnAnchorThatDiffersOnlyInTrailingWhitespace_NamesTheLineOnBothSides(string before, string anchor, string expected)
    {
        var remedy = TrailingBlanks.Remedy(before, anchor);

        Assert.NotNull(remedy);
        Assert.StartsWith("it matches once trailing whitespace at line ends is ignored: ", remedy, StringComparison.Ordinal);
        Assert.Contains(expected, remedy, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("    int M() => Call(a,\n        b,\n      c);\n", "Call(a,\n    b,\n    c);")]
    [InlineData("alpha \nbeta\n", "alpha  beta")]
    [InlineData("alpha\nbeta\n", "gamma \ndelta")]
    public void Remedy_ForAnyOtherMismatch_SaysNothing(string before, string anchor) =>
        Assert.Null(TrailingBlanks.Remedy(before, anchor));
}
