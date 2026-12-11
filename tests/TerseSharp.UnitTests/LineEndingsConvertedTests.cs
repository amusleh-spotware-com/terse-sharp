using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LineEndingsConvertedTests
{
    [Fact]
    public void Converted_CrlfContentOntoAnLfWorkspace_NamesBothEndings() =>
        Assert.Equal("NOTE lineEndings=lf (content was crlf) - a new file takes the workspace's line ending", LineEndings.Converted("a\r\nb\r\n", "\n"));

    [Fact]
    public void Converted_MixedContentOntoAnLfWorkspace_SaysMixed() =>
        Assert.Contains("lineEndings=lf (content was mixed)", LineEndings.Converted("a\r\nb\nc", "\n"), StringComparison.Ordinal);

    [Fact]
    public void Converted_LfContentOntoACrlfWorkspace_IsNullBecauseLfIsWhatEveryCallerSends() =>
        Assert.Null(LineEndings.Converted("a\nb\n", "\r\n"));

    [Fact]
    public void Converted_ContentAlreadyInTheWrittenEnding_IsNull() =>
        Assert.Null(LineEndings.Converted("a\nb\n", "\n"));

    [Fact]
    public void Converted_ContentWithNoLineBreak_IsNull() =>
        Assert.Null(LineEndings.Converted("one line", "\r\n"));
}
