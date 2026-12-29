using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class FileEncodingTests
{
    [Fact]
    public void Detect_ForBytesThatAreNotUtf8_NamesAnEncodingThatWritesTheSameBytesBack()
    {
        byte[] every = [.. Enumerable.Range(0, 256).Select(value => (byte)value)];
        var encoding = FileEncoding.Detect(every);

        Assert.False(FileEncoding.IsUnicode(encoding));
        Assert.Equal(every, encoding.GetBytes(encoding.GetString(every)));
        Assert.False(FileEncoding.Holds(encoding, "\uFFFD"));
    }
}
