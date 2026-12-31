using System.Globalization;
using System.Text;
using System.Xml.Linq;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class XamlElementWalkTests
{
    private static readonly string[] Names = ["a", "b", "p:a"];

    [Fact]
    public void Elements_OfAnyTree_AreNamedInDocumentOrderWithTheirPlaceAmongEqualSiblings()
    {
        var random = new Random(5);

        for (var round = 0; round < 500; round++)
        {
            var text = Drawn(random, 0).ToString();
            var document = XamlDocument.Parse("x.xaml", text).Value;

            Assert.NotNull(document);
            Assert.Equal(
                Walked(document.Document.Root, string.Empty),
                document.Elements().Select(static element => $"{element.Path}:{element.Line}"));
        }
    }

    private static StringBuilder Drawn(Random random, int depth)
    {
        var name = Names[random.Next(Names.Length)];
        var text = new StringBuilder("<").Append(name).Append(" xmlns:p=\"urn:p\">\n");

        for (var count = depth > 4 ? 0 : random.Next(4); count > 0; count--)
            text.Append(Drawn(random, depth + 1));

        return text.Append("</").Append(name).Append('>');
    }

    private static IEnumerable<string> Walked(XElement? element, string parent)
    {
        if (element is null)
            yield break;

        var siblings = element.Parent?.Elements(element.Name).ToArray() ?? [element];
        var index = Array.IndexOf(siblings, element).ToString(CultureInfo.InvariantCulture);
        var path = parent + (parent.Length is 0 ? "" : "/") + element.Name.LocalName + (siblings.Length > 1 ? $"[{index}]" : "");

        yield return $"{path}:{XamlDocument.Line(element)}";

        foreach (var descendant in element.Elements().SelectMany(child => Walked(child, path)))
            yield return descendant;
    }
}
