using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class XamlScopesTests
{
    [Theory]
    [InlineData("ControlTemplate")]
    [InlineData("DataTemplate")]
    [InlineData("HierarchicalDataTemplate")]
    [InlineData("TreeDataTemplate")]
    [InlineData("ItemsPanelTemplate")]
    [InlineData("Style")]
    [InlineData("ControlTheme")]
    public void OfName_ForPartsOfTwoElementsThatOpenAScope_Differs(string opener)
    {
        var scopes = NameScopes($"<{opener}><Grid><Part /></Grid></{opener}><{opener}><Part /></{opener}><Part />");

        Assert.Equal(3, scopes.Distinct().Count());
        Assert.Equal(default, scopes[2]);
    }

    [Theory]
    [InlineData("<Grid><Part /></Grid><Button.Template><Part /></Button.Template>")]
    [InlineData("<ControlTemplate><VisualStateManager.VisualStateGroups><Part /></VisualStateManager.VisualStateGroups><Grid><Part /></Grid></ControlTemplate>")]
    public void OfName_ForPartsThatShareAScope_IsTheSame(string markup)
    {
        var scopes = NameScopes(markup);

        Assert.Equal(2, scopes.Length);
        Assert.Equal(scopes[0], scopes[1]);
    }

    [Fact]
    public void OfKey_IsTheDictionaryThatHoldsTheElement()
    {
        var scopes = Parts("<Grid.Resources><Part /><Part /></Grid.Resources><ResourceDictionary><Part /></ResourceDictionary>")
            .Select(static part => XamlScopes.OfKey(part.Element))
            .ToArray();

        Assert.Equal(scopes[0], scopes[1]);
        Assert.NotEqual(scopes[0], scopes[2]);
    }

    private static XamlPosition[] NameScopes(string markup) =>
        [.. Parts(markup).Select(static part => XamlScopes.OfName(part.Element))];

    private static IEnumerable<XamlElementInfo> Parts(string markup) => XamlDocument
        .Parse("View.xaml", "<Root>" + markup + "</Root>")
        .Value!
        .Elements()
        .Where(static element => element.TypeName is "Part");
}
