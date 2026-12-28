using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SymbolSearchInactiveTests
{
    [Theory]
    [InlineData("NotDebug", "NotDebug")]
    [InlineData("Conditional.App.Calls.NotDebug", "NotDebug")]
    [InlineData("Calls.NotDebug(System.Int32)", "NotDebug")]
    [InlineData("Box<Trading.Order>", "Box")]
    [InlineData("Calls.", "")]
    public void SimpleName_KeepsTheLastSegmentWithoutParametersOrTypeArguments(string query, string expected) =>
        Assert.Equal(expected, SymbolSearch.SimpleName(query));
}
