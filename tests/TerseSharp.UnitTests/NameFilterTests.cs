using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class NameFilterTests
{
    [Theory]
    [InlineData("OnSizeChanged", "Visible|Size|Dpi", true)]
    [InlineData("OnSizeChanged", "Visible | dpi ", false)]
    [InlineData("OnSizeChanged", "size", true)]
    [InlineData("OnSizeChanged", "|", false)]
    [InlineData("OnSizeChanged", null, true)]
    public void Matches_TreatsEveryBarAsAnAlternativeAndIgnoresCaseAndBlankTerms(string name, string? filter, bool expected) =>
        Assert.Equal(expected, NameFilter.Matches(name, filter));
}
