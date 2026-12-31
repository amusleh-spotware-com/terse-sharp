using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class TextLineTests
{
    [Fact]
    public void MoveTo_AnyPlaceOfAnyText_NumbersLinesAsAStreamReaderDoes()
    {
        var random = new Random(11);

        for (var round = 0; round < 3000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(30)).Select(_ => "ab\r\n\u2028\f"[random.Next(6)]));

            Assert.Equal(Expected(text), Found(text));
        }
    }

    private static List<string> Expected(string text)
    {
        using var reader = new StringReader(text);
        List<string> found = [];
        var number = 0;

        while (reader.ReadLine() is { } line)
        {
            number++;

            if (line.Contains('b', StringComparison.Ordinal))
                found.Add($"{number}:{line}");
        }

        return found;
    }

    private static List<string> Found(string text)
    {
        var line = new TextLine(text);
        List<string> found = [];

        for (var next = text.IndexOf('b', StringComparison.Ordinal); next >= 0; next = line.After("b"))
        {
            line.MoveTo(next);
            found.Add($"{line.Number}:{line.Text}");
        }

        return found;
    }
}
