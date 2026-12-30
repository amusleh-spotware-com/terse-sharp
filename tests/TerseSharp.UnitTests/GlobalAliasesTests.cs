using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class GlobalAliasesTests
{
    [Theory]
    [InlineData("global using Id = System.Int32;", true)]
    [InlineData("global \r\n using Id = System.Int32;", true)]
    [InlineData("global /* shared */ using Id = System.Int32;", true)]
    [InlineData("// global using", true)]
    [InlineData("var x = global::System.Int32.MaxValue;", false)]
    [InlineData("int globalCount = 1;", false)]
    [InlineData("using System;", false)]
    [InlineData("", false)]
    public void MayHold_ForAFilesBytes_IsFalseOnlyWhereNoGlobalUsingCanBe(string text, bool expected) =>
        Assert.Equal(expected, GlobalAliases.MayHold(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void MayHold_ForUtf16Text_IsAlwaysTrue() =>
        Assert.True(GlobalAliases.MayHold([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("class C;")]));
}
