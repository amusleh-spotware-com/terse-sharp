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

    [Theory]
    [InlineData("http://schemas.microsoft.com/dotnet/2021/maui", 2)]
    [InlineData("http://xamarin.com/schemas/2014/forms", 2)]
    [InlineData("http://schemas.microsoft.com/winfx/2006/xaml/presentation", 1)]
    public void OfName_ForPartsOfTwoStateGroups_IsOneScopeForEachGroupInMauiAlone(string dialect, int expected) =>
        Assert.Equal(expected, NameScopes($"<Grid xmlns=\"{dialect}\"><VisualStateGroup><Part /></VisualStateGroup><VisualStateGroup><Part /></VisualStateGroup></Grid>").Distinct().Count());

    [Theory]
    [InlineData("http://schemas.microsoft.com/dotnet/2021/maui", 2)]
    [InlineData("http://xamarin.com/schemas/2014/forms", 2)]
    [InlineData("http://schemas.microsoft.com/winfx/2006/xaml/presentation", 1)]
    public void OfName_ForTheStatesAndGroupsOfTwoMauiControls_IsOneScopeForEachControl(string dialect, int expected)
    {
        const string List = "<Button><VisualStateManager.VisualStateGroups><VisualStateGroup><VisualState /></VisualStateGroup><VisualStateGroup><VisualState /></VisualStateGroup></VisualStateManager.VisualStateGroups></Button>";
        var markup = $"<Grid xmlns=\"{dialect}\">{List}{List}</Grid>";

        Assert.Equal(expected, Parts(markup, "VisualState").Select(static state => XamlScopes.OfName(state.Element)).Distinct().Count());
        Assert.Equal(expected, Parts(markup, "VisualStateGroup").Select(static group => XamlScopes.OfName(group.Element)).Distinct().Count());
    }

    [Fact]
    public void Key_IsTheDirectiveAndNotAPropertyNamedKey() => Assert.Equal(
        [null, "Flat"],
        Parts("<Part Key=\"F5\" /><Part xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Key=\"Flat\" />").Select(static part => part.Key));

    private static XamlPosition[] NameScopes(string markup) =>
        [.. Parts(markup).Select(static part => XamlScopes.OfName(part.Element))];

    private static IEnumerable<XamlElementInfo> Parts(string markup, string type = "Part") => XamlDocument
        .Parse("View.xaml", "<Root>" + markup + "</Root>")
        .Value!
        .Elements()
        .Where(element => string.Equals(element.TypeName, type, StringComparison.Ordinal));
}
