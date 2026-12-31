using System.Text;
using System.Xml;
using System.Xml.Linq;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ResxReaderTests
{
    private static readonly string[] Pieces =
    [
        "<data name=\"Alpha\" xml:space=\"preserve\">\n    <value>First</value>\n    <comment>note</comment>\n  </data>",
        "<data name=\"Beta\" type=\"System.Drawing.Color, System.Drawing\">Blue</data>",
        "<data name=\"Gamma\" mimetype=\"application/x\"><value>AAEC</value></data>",
        "<data name=\"Self\" />",
        "<data name=\"\"><value>nameless</value></data>",
        "<data><value>no name</value></data>",
        "<data name=\"CommentFirst\"><comment>before</comment><value>after</value></data>",
        "<data name=\"NoValue\"><comment>only</comment> tail </data>",
        "<data name=\"TwoComments\"><comment>one</comment><comment>two</comment></data>",
        "<data name=\"TwoValues\"><value>one</value><value>two</value></data>",
        "<data name=\"Nested\"><value>a<b>c<value>d</value></b>e</value></data>",
        "<data name=\"Deep\"><other><value>inner</value><comment>x</comment></other></data>",
        "<data name=\"Empty\"><value></value></data>",
        "<data name=\"EmptySelf\"><value/><comment/></data>",
        "<data name=\"Blank\"><value>   </value></data>",
        "<data name=\"BlankKept\" xml:space=\"preserve\"><value>   </value></data>",
        "<data name=\"Cdata\"><value>a<![CDATA[<b> & ]]>c</value></data>",
        "<data name=\"Entities &amp; &#x41;\"><value>&lt;&#10;&amp;é</value></data>",
        "<data name=\"Multi\"><value>one\n  two\r\nthree</value></data>",
        "<data name='Quotes' type=''><value>x</value></data>",
        "<x:data xmlns:x=\"urn:x\" name=\"Prefixed\" x:type=\"t\" x:name=\"other\"><x:value>p</x:value></x:data>",
        "<!-- <data name=\"Commented\"/> -->",
        "<?pi data?>",
        "<resheader name=\"r\"><value>h</value></resheader>",
        "<group><data name=\"Lower\"><value>v</value></data></group>",
        "text",
        "\n",
        "\r\n",
        "\r",
        "  ",
        "<data name=\"" + LongName + "\"><value>long</value></data>",
        "<data name=\"Exact" + ExactName + "\"><value>exact</value></data>",
        "<data name=\"" + SplitName + "\"><value>split</value></data>",
        "<data name=\"Broken\"><value>",
        "</data>",
    ];

    private static string SplitName => new string('n', 255) + "\U0001F600tail";

    private const string LongName = "LongName_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789";
    private const string ExactName = "_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_0123456789_01234567";

    [Fact]
    public void Read_OfAnyMixOfElements_AnswersWhatTheDocumentModelAnswers()
    {
        var random = new Random(20270101);

        Assert.Equal(256, "Exact".Length + ExactName.Length);

        for (var round = 0; round < 6000; round++)
        {
            var text = Drawn(random);

            Assert.Equal(Expected(text), Read(text));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("<root>")]
    [InlineData("<root/><root/>")]
    [InlineData("<root><data name='a' name='b'/></root>")]
    [InlineData("<!DOCTYPE root [<!ENTITY hi \"there\"><!ATTLIST data type CDATA \"d\">]><root><data name='a'><value>&hi;</value></data></root>")]
    [InlineData("<root/> junk")]
    public void Read_OfAnOddDocument_AnswersOrFailsAsTheDocumentModelDoes(string text) =>
        Assert.Equal(Expected(text), Read(text));

    private static string Drawn(Random random)
    {
        var text = new StringBuilder(random.Next(4) is 0 ? string.Empty : "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n").Append("<root>");
        var broken = random.Next(20) is 0 ? 0 : 2;

        for (var count = random.Next(12); count > 0; count--)
            text.Append(Pieces[random.Next(Pieces.Length - broken)]);

        return text.Append("</root>").ToString();
    }

    private static string Read(string text) => Answered(() => ResxReader.Read(text.AsMemory(), new TextPool()));

    private static string Expected(string text) => Answered(() => Modelled(text, XDocument.Parse(text, LoadOptions.SetLineInfo)));

    private static string Answered(Func<IEnumerable<ResxEntry>> read)
    {
        try
        {
            return string.Join('\n', read().Select(static entry => entry.ToString()));
        }
        catch (XmlException failure)
        {
            return failure.Message;
        }
        catch (ArgumentOutOfRangeException)
        {
            return "a lone carriage return put the element past the end of the text";
        }
    }

    private static IEnumerable<ResxEntry> Modelled(string text, XDocument document)
    {
        int[] starts = [0, .. text.Index().Where(static character => character.Item is '\n').Select(static character => character.Index + 1)];

        return (document.Root?.Elements() ?? [])
            .Where(static element => element.Name.LocalName is "data")
            .Select(element => Modelled(text, starts, element))
            .OfType<ResxEntry>();
    }

    private static ResxEntry? Modelled(string text, int[] starts, XElement element)
    {
        if (element.Attribute("name")?.Value is not { Length: > 0 } name)
            return null;

        var info = (IXmlLineInfo)element;
        var start = Math.Max(starts[Math.Clamp(info.LineNumber - 1, 0, starts.Length - 1)] + info.LinePosition - 2, 0);
        var marker = element.IsEmpty ? "/>" : "</data>";
        var found = text.IndexOf(marker, start, StringComparison.Ordinal);

        return found < 0
            ? null
            : new(name, Child(element, "value")?.Value ?? element.Value, Child(element, "comment")?.Value, KindOf(element), element.Attribute(XNamespace.Xml + "space") is not null, info.LineNumber, start, found + marker.Length - start);
    }

    private static XElement? Child(XElement element, string name) =>
        element.Elements().FirstOrDefault(child => child.Name.LocalName.Equals(name, StringComparison.Ordinal));

    private static ResxEntryKind KindOf(XElement element) => (element.Attribute("mimetype"), element.Attribute("type")) switch
    {
        (not null, _) => ResxEntryKind.Binary,
        (_, not null) => ResxEntryKind.Typed,
        _ => ResxEntryKind.Text,
    };
}
