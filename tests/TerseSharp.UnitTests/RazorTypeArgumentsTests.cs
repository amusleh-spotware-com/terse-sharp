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
    public void Parse_ForTypeArgumentsInCode_ListsOnlyTheTags(string markup, string expected)
    {
        var document = RazorDocument.Parse("Sample.razor", markup);

        Assert.Equal(expected, string.Join(',', document.Elements.Select(static element => element.TagName)));
        Assert.Empty(document.Issues);
    }
}
