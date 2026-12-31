using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorAttributeValueTests
{
    [Theory]
    [InlineData("""<Badge Kind=@(1 > 0 ? "a" : "b") />""", """@(1 > 0 ? "a" : "b")""")]
    [InlineData("""<Badge Kind=@(Pick("a )", ')') + " >") />""", """@(Pick("a )", ')') + " >")""")]
    [InlineData("""<Badge Kind=@Pick("x > y", ')') />""", """@Pick("x > y", ')')""")]
    [InlineData("""<Badge Kind=@names[names.Length > 5 ? 1 : 0]!.Trim()/>""", "@names[names.Length > 5 ? 1 : 0]!.Trim()")]
    [InlineData("""<Badge Kind=@names?[ 0 ]?.Pad( 3 ) />""", "@names?[ 0 ]?.Pad( 3 )")]
    [InlineData("""<Badge Kind=@await Load("a b") />""", """@await Load("a b")""")]
    [InlineData("""<Badge Kind=a@(b + c)d />""", "a@(b + c)d")]
    [InlineData("""<Badge Kind="@Pick("a > b", 'c')" />""", """@Pick("a > b", 'c')""")]
    [InlineData("""<Badge Kind="@@(" />""", "@@(")]
    [InlineData("""<Badge Kind=@name/>""", "@name")]
    [InlineData("""<Badge Kind=a/>""", "a")]
    [InlineData("""<Badge Kind=/a/b />""", "/a/b")]
    [InlineData("""<Badge Kind=@@(a) />""", "@@(a)")]
    [InlineData("""<Badge Kind=@Pick(1 />""", "@Pick(1")]
    [InlineData("""<Badge Kind=@name?(b />""", "@name?(b")]
    public void Parse_ForAnAttributeValue_EndsItAfterTheWholeExpression(string tag, string expected)
    {
        var document = RazorDocument.Parse("Sample.razor", tag + "\n<p>after</p>\n");

        Assert.Equal("Badge,p", string.Join(',', document.Elements.Select(static element => element.Path)));
        Assert.Equal((expected, true), (document.Elements[0].Attribute("Kind")?.Value, document.Elements[0].SelfClosing));
        Assert.Equal(tag.Length, document.Elements[0].Span.End);
        Assert.Empty(document.Issues);
    }

    [Theory]
    [InlineData("""<Badge Kind=@(1 > 0 ? "a" : "b") />""")]
    [InlineData("""<Badge Kind=@Pick("/>", 'c') />""")]
    [InlineData("""<Badge Kind=@names[1 > 0 ? 0 : 1]/>""")]
    public void CloseOf_AroundASelfClosedCopyWithAnUnquotedValue_IsTheLastClosingTag(string inner)
    {
        var markup = "<Badge Kind=\"outer\">\n    " + inner + "\n</Badge>";

        Assert.Equal(markup.Length, RazorMarkup.CloseOf(markup + "\n<p>after</p>\n", RazorDocument.Parse("Sample.razor", markup).Elements[0]));
    }
}
