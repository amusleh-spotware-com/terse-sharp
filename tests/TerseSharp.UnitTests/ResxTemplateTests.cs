using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ResxTemplateTests
{
    private static readonly string[] Pieces =
    [
        "<data name=\"A\"><value>a</value></data>",
        "<data name=\"B\">\n    <value>b</value>\n  </data>",
        "<data name=\"C\"/>",
        "<resheader name=\"r\"><value>h</value></resheader>",
        "\n",
        "\n  ",
        "\r\n",
        "  ",
    ];

    [Fact]
    public void Of_AnyFile_IsTheTextWithEveryEntryRemovedOneByOne()
    {
        var random = new Random(9);

        for (var round = 0; round < 5000; round++)
        {
            var text = "<root>" + string.Concat(Enumerable.Range(0, random.Next(14)).Select(_ => Pieces[random.Next(Pieces.Length)])) + "</root>";

            var document = ResxDocument.Parse("a.resx", text).Value;

            Assert.NotNull(document);
            Assert.Equal(Answered(() => ResxTemplate.OneByOne(document)), Answered(() => ResxTemplate.Of(document)));
        }
    }

    private static string Answered(Func<string> made)
    {
        try
        {
            return made();
        }
        catch (ArgumentOutOfRangeException failure)
        {
            return failure.GetType().Name;
        }
    }
}
