using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorTypeArgumentsTests
{
    [Theory]
    [InlineData("@foreach (var option in Options)\n{\n    var same = EqualityComparer<TValue>.Default.Equals(option, Value);\n    <Badge />\n}", "Badge")]
    [InlineData("@if (Items.OfType<string>().Any())\n{\n    <Badge />\n}", "Badge")]
    [InlineData("@if (shown)\n{\n    Dictionary<string, List<Card>> known = [];\n    <Badge />\n}", "Badge")]
    [InlineData("@if (shown)\n{\n    var cards = new List<Card>();\n    <Card>a</Card>\n}", "Card")]
    [InlineData("<p>Total<small>(net)</small> a<Badge />b<br> c<Card>d</Card></p>", "p,small,Badge,br,Card")]
    [InlineData("<p>Glued<Badge><Badge Kind=\"a > b\" /></Badge></p>", "p,Badge,Badge")]
    [InlineData("<p>Glued<Badge><Badge Kind=\"@(string.Concat(\"a > b\"))\" /></Badge></p>", "p,Badge,Badge")]
    public void Parse_ForTypeArgumentsInCode_ListsOnlyTheTags(string markup, string expected)
    {
        var document = RazorDocument.Parse("Sample.razor", markup);

        Assert.Equal(expected, string.Join(',', document.Elements.Select(static element => element.TagName)));
        Assert.Empty(document.Issues);
    }

    [Theory]
    [InlineData("<Badge Kind=\"a\">\n  <Badge Kind=\"@(string.Concat(\"<br/>\"))\">inner</Badge>\n</Badge>\n")]
    [InlineData("<Badge Kind=\"a\">\n  <Badge Kind=\"a > b\" />\n</Badge>\n")]
    public void CloseOf_AroundANestedTagOfTheSameName_IsTheLastClosingTag(string markup) =>
        Assert.Equal(markup.LastIndexOf("</Badge>", StringComparison.Ordinal) + "</Badge>".Length, RazorMarkup.CloseOf(markup, RazorDocument.Parse("Sample.razor", markup).Elements[0]));
}
