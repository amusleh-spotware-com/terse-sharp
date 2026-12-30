using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ContentSketchTests
{
    [Theory]
    [InlineData(40)]
    [InlineData(4_000)]
    [InlineData(400_000)]
    public void MayHold_ForEveryPieceOfTheContent_IsTrue(int length)
    {
        var random = new Random(length);
        var content = new byte[length];

        random.NextBytes(content);

        for (var index = 0; index < content.Length; index++)
            content[index] = (byte)(' ' + (content[index] % 95));

        var sketch = Drawn(content);

        for (var round = 0; round < 2_000; round++)
        {
            var size = random.Next(1, Math.Min(30, length));
            var piece = Encoding.UTF8.GetString(content, random.Next(length - size), size);

            Assert.True(Need(piece).MayMatch(sketch), piece);
        }
    }

    [Fact]
    public void MayMatch_ForTextTheContentDoesNotHold_RulesItOut()
    {
        var sketch = Drawn("public sealed class OrderService { private readonly IOrderRepository repository; }"u8);

        Assert.False(Need("CancelPendingOrders").MayMatch(sketch));
        Assert.True(Need("IOrderRepository").MayMatch(sketch));
        Assert.True(SearchNeed.Of(["CancelPendingOrders", "sealed"], regex: false).MayMatch(sketch));
    }

    [Fact]
    public void MayMatch_ForAPatternTooShortToProveAnything_IsTrue() =>
        Assert.True(Need("zz").MayMatch(Drawn("nothing of the kind"u8)));

    [Fact]
    public void MayMatch_ForBinaryContent_IsFalseEvenForAPatternThatProvesNothing() =>
        Assert.False(Need("z").MayMatch(new ContentSketch(FileProof.Unproven, 0, [])));

    [Fact]
    public void Mark_InOverlappingWindows_DrawsWhatOnePassDraws()
    {
        byte[] content = [.. Enumerable.Range(0, 5_000).Select(static index => (byte)('a' + (index * index % 23)))];
        using var whole = SketchCanvas.For(content.Length);
        using var windowed = SketchCanvas.For(content.Length);

        whole.Mark(content);

        for (var at = 0; at < content.Length; at += 98)
            windowed.Mark(content.AsSpan(at, Math.Min(100, content.Length - at)));

        Assert.Equal(whole.Finished(), windowed.Finished());
    }

    [Fact]
    public void Finished_ForASmallFile_StaysSmall() =>
        Assert.InRange(Drawn(new byte[6_000]).Bytes, 1, 64);

    private static SearchNeed Need(string literal) => SearchNeed.Of([literal], regex: false);

    private static ContentSketch Drawn(ReadOnlySpan<byte> content)
    {
        using var canvas = SketchCanvas.For(content.Length);

        canvas.Mark(content);

        return new(FileProof.Unproven, 0, canvas.Finished());
    }
}
