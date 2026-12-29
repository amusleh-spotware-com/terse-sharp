using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class XamlFaultsTests : IDisposable
{
    private const string Code = """
        #nullable enable
        using System;
        using System.ComponentModel;
        namespace Fixture;
        public interface IShown { string Label { get; } }
        public sealed class Order
        {
            public decimal Total => 1m;
            public bool IsLate => false;
            public bool IsPaid { get; set; }
            public bool? IsSent { get; set; }
            public string Name { get; set; } = "";
            public string Code { get; private set; } = "";
            public string Once { get; init; } = "";
            public IShown? Shown { get; set; }
        }
        public sealed class OneWayConverter
        {
            public object Convert(object value) => value;
            public object ConvertBack(object value) => throw new NotSupportedException();
        }
        public sealed class BothWaysConverter
        {
            public object Convert(object value) => value;
            public object ConvertBack(object value) => value;
        }
        public sealed class Watched : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;
            public string Name { get; set; } = "";
            public string Fixed { get; } = "";
        }
        public sealed class Shell { public Watched Model { get; } = new(); }
        """;

    private const string Language = """ xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" """;

    private const string Presentation = """ xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" """;

    private const string Wpf = "<UserControl" + Presentation + Language + """xmlns:d="http://schemas.microsoft.com/expression/blend/2008" xmlns:vm="clr-namespace:Fixture" d:DataContext="{d:DesignInstance Type=vm:Order}">""";

    private const string Avalonia = """<UserControl xmlns="https://github.com/avaloniaui" """ + Language + ">";

    private const string WinUi = "<Page" + Presentation + Language + """xmlns:vm="using:Fixture" x:Class="Fixture.Shell">""";

    private const string Items = " - keep ItemsSource or the inline items, not both";

    private const string PublicSetter = ", which has no public setter, and that throws - bind with Mode=OneWay, or give ";

    private const string ColumnFix = ", but a column is in no tree and has no DataContext, so it stays empty - give the binding a Source: {x:Reference name}, or a binding proxy in the resources";

    private const string PopupFix = " from inside a ContextMenu, which is outside that tree, so it stays empty - start at the element it opens on: Path=PlacementTarget.DataContext, RelativeSource={RelativeSource AncestorType=ContextMenu}";

    private const string RawValue = " with StringFormat, which only a string property applies, so the raw value shows - ";

    private const string NotConverted = ", which does not convert, so it stays visible - add a BooleanToVisibilityConverter, or switch it with a DataTrigger";

    private const string Unnamed = " shows only an icon and has no accessible name, so a screen reader just says button - add AutomationProperties.Name";

    private const string EndlessHeight = ", which gives it endless height, so it builds every item - put it in a * row of a Grid, or give it a MaxHeight";

    private const string Triggered = """<Border.Style><Style TargetType="Border"><Style.Triggers><DataTrigger Value="True"><Setter Property="Background" Value="Green" /></DataTrigger></Style.Triggers></Style></Border.Style>""";

    private const string TwoRows = "<Grid.RowDefinitions><RowDefinition Height=\"Auto\" /><RowDefinition /></Grid.RowDefinitions>";

    private const string Converters = """<StackPanel.Resources><vm:OneWayConverter x:Key="Shown" /><vm:BothWaysConverter x:Key="Both" /></StackPanel.Resources>""";

    private const string Themed = """<StackPanel.Resources><ResourceDictionary><ResourceDictionary.ThemeDictionaries><ResourceDictionary x:Key="Dark"><SolidColorBrush x:Key="Panel" /></ResourceDictionary></ResourceDictionary.ThemeDictionaries><SolidColorBrush x:Key="Plain" /></ResourceDictionary></StackPanel.Resources>""";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-xaml-faults-");

    public void Dispose() => directory.Delete(recursive: true);

    [Theory]
    [InlineData("""<ListBox ItemsSource="{Binding Orders}"><ListBoxItem /><ListBoxItem /></ListBox>""", "XAML006  ListBox has ItemsSource and 2 inline item(s), and that throws" + Items)]
    [InlineData("""<ComboBox x:Name="Pick" ItemsSource="{Binding Orders}"><ComboBox.Items><ComboBoxItem /></ComboBox.Items></ComboBox>""", "XAML006  ComboBox#Pick has ItemsSource and 1 inline item(s), and that throws" + Items)]
    [InlineData("""<TextBox Text="{Binding Total}" />""", "XAML007  TextBox writes Text back to Order.Total" + PublicSetter + "Total a public setter")]
    [InlineData("""<TextBox Text="{Binding Path=Code, UpdateSourceTrigger=PropertyChanged}" />""", "XAML007  TextBox writes Text back to Order.Code" + PublicSetter + "Code a public setter")]
    [InlineData("""<ProgressBar Value="{Binding Total}" />""", "XAML007  ProgressBar writes Value back to Order.Total" + PublicSetter + "Total a public setter")]
    [InlineData("""<TextBlock Text="{Binding Total, Mode=TwoWay}" />""", "XAML007  TextBlock writes Text back to Order.Total" + PublicSetter + "Total a public setter")]
    [InlineData("""<ListBox><ListBox.ItemTemplate><DataTemplate DataType="{x:Type vm:Order}"><CheckBox IsChecked="{Binding IsLate}" /></DataTemplate></ListBox.ItemTemplate></ListBox>""", "XAML007  CheckBox writes IsChecked back to Order.IsLate" + PublicSetter + "IsLate a public setter")]
    [InlineData("<StackPanel>" + Converters + """<TextBox Text="{Binding Name, Converter={StaticResource Shown}}" /></StackPanel>""", "XAML007  TextBox writes Text back through OneWayConverter, whose ConvertBack throws - bind with Mode=OneWay, or implement ConvertBack")]
    [InlineData("""<DataGrid><DataGrid.Columns><DataGridTextColumn Header="{Binding Name}" /></DataGrid.Columns></DataGrid>""", "XAML008  DataGridTextColumn binds Header" + ColumnFix)]
    [InlineData("""<DataGrid><DataGrid.Columns><DataGridTextColumn Visibility="{Binding IsPaid, ElementName=root}" /></DataGrid.Columns></DataGrid>""", "XAML008  DataGridTextColumn binds Visibility" + ColumnFix)]
    [InlineData("""<Button><Button.ContextMenu><ContextMenu><MenuItem Command="{Binding Name, ElementName=root}" /></ContextMenu></Button.ContextMenu></Button>""", "XAML008  MenuItem binds Command to ElementName=root" + PopupFix)]
    [InlineData("""<Button><Button.ContextMenu><ContextMenu><MenuItem Command="{Binding Name, RelativeSource={RelativeSource AncestorType={x:Type Window}}}" /></ContextMenu></Button.ContextMenu></Button>""", "XAML008  MenuItem binds Command to AncestorType=Window" + PopupFix)]
    [InlineData("""<Label Content="{Binding Total, StringFormat={}{0:F2}}" />""", "XAML009  Label formats Content" + RawValue + "move the format to ContentStringFormat")]
    [InlineData("""<Border ToolTip="{Binding Total, StringFormat='{}{0:N2}, EUR'}" />""", "XAML009  Border formats ToolTip" + RawValue + "use a <ToolTip> element with ContentStringFormat")]
    [InlineData("""<Border Visibility="{Binding IsPaid}" />""", "XAML010  Border binds Visibility to the bool Order.IsPaid" + NotConverted)]
    [InlineData("""<Border Visibility="{Binding IsSent}" />""", "XAML010  Border binds Visibility to the bool Order.IsSent" + NotConverted)]
    [InlineData("<Border Background=\"Red\">" + Triggered + "</Border>", "XAML011  Border sets Background itself, which beats the trigger of its own style, so the trigger never shows - move the value into a <Setter> of that style, above its triggers")]
    [InlineData("""<Border><Border.Resources><Style x:Key="S" TargetType="Button"><Setter Property="Content"><Setter.Value><TextBlock /></Setter.Value></Setter></Style></Border.Resources></Border>""", "XAML012  Setter gives every element of the style the same TextBlock, and a control has one parent - set the matching template property to a DataTemplate that holds the TextBlock")]
    [InlineData("""<StackPanel><StackPanel.Resources><Path x:Key="Icon" /></StackPanel.Resources><Button Content="{StaticResource Icon}" /><Button Content="{StaticResource Icon}" /></StackPanel>""", "XAML012  Path is one resource 'Icon' placed in 2 parents, and a control has one - add x:Shared=\"False\" to the resource")]
    [InlineData("<Grid>" + TwoRows + """<Border Grid.Row="2" /></Grid>""", "XAML013  Border is in Grid.Row 2, past the last of 2, so it lands on top of that one - add the RowDefinition, or correct the index")]
    [InlineData("""<Grid><Border Grid.Column="1" /></Grid>""", "XAML013  Border is in Grid.Column 1, past the last of 1, so it lands on top of that one - add the ColumnDefinition, or correct the index")]
    [InlineData("""<Border Background="{StaticResource Late}"><Border.Resources><SolidColorBrush x:Key="Late" /></Border.Resources></Border>""", "XAML014  Border reads 'Late' with StaticResource before the line that declares it, and that throws - move the resource above its first use, or use DynamicResource")]
    [InlineData("""<StackPanel><ListBox ItemsSource="{Binding Orders}" /></StackPanel>""", "XAML015  ListBox is bound to ItemsSource in a StackPanel" + EndlessHeight)]
    [InlineData("""<ScrollViewer><Border><DataGrid ItemsSource="{Binding Orders}" /></Border></ScrollViewer>""", "XAML015  DataGrid is bound to ItemsSource in a ScrollViewer" + EndlessHeight)]
    [InlineData("<Grid>" + TwoRows + """<ListView ItemsSource="{Binding Orders}" /></Grid>""", "XAML015  ListView is bound to ItemsSource in an Auto row" + EndlessHeight)]
    [InlineData("""<StackPanel Orientation="Horizontal"><TextBlock TextWrapping="Wrap" /></StackPanel>""", "XAML016  TextBlock asks to wrap in a horizontal StackPanel, which gives it endless width, so it runs off the edge - use a Grid with a * column or a DockPanel, or set MaxWidth")]
    [InlineData("<Button><Path /></Button>", "XAML018  Button" + Unnamed)]
    [InlineData("""<Button Content="&#xE711;" />""", "XAML018  Button" + Unnamed)]
    [InlineData("""<Button><Viewbox><TextBlock Text="&#xE711;" /></Viewbox></Button>""", "XAML018  Button" + Unnamed)]
    public void Faults_ForWpfMarkupThatFailsAtRunTime_NameIt(string markup, string finding) =>
        Assert.Equal(["View.xaml:1  " + finding], Faults(Wpf, markup));

    [Theory]
    [InlineData("""<ListBox ItemsSource="{Binding Orders}"><ListBox.ItemTemplate><DataTemplate /></ListBox.ItemTemplate></ListBox>""")]
    [InlineData("<ListBox><ListBoxItem /></ListBox>")]
    [InlineData("""<ListBox ItemsSource="{x:Null}"><ListBoxItem /></ListBox>""")]
    [InlineData("""<TextBox Text="{Binding Total, Mode=OneWay}" />""")]
    [InlineData("""<TextBlock Text="{Binding Total}" />""")]
    [InlineData("""<TextBox Text="{Binding Name}" />""")]
    [InlineData("""<TextBox Text="{Binding Once}" />""")]
    [InlineData("""<TextBox Text="{Binding Shown.Label}" />""")]
    [InlineData("""<TextBox Text="{Binding Missing}" />""")]
    [InlineData("""<TextBox Text="{Binding Total, ElementName=other}" />""")]
    [InlineData("""<StackPanel DataContext="{Binding Shown}"><TextBox Text="{Binding Total}" /></StackPanel>""")]
    [InlineData("""<ListBox><ListBox.ItemTemplate><DataTemplate><TextBox Text="{Binding Total}" /></DataTemplate></ListBox.ItemTemplate></ListBox>""")]
    [InlineData("""<vm:Shell><TextBox Text="{Binding Total}" /></vm:Shell>""")]
    [InlineData("<StackPanel>" + Converters + """<TextBox Text="{Binding Name, Converter={StaticResource Both}}" /></StackPanel>""")]
    [InlineData("<StackPanel>" + Converters + """<TextBox Text="{Binding Name, Mode=OneWay, Converter={StaticResource Shown}}" /></StackPanel>""")]
    [InlineData("<StackPanel>" + Converters + """<TextBox IsReadOnly="True" Text="{Binding Name, Converter={StaticResource Shown}}" /></StackPanel>""")]
    [InlineData("<StackPanel>" + Converters + """<TextBlock Text="{Binding Name, Converter={StaticResource Shown}}" /></StackPanel>""")]
    public void Faults_ForABindingThatWorks_AreEmpty(string markup) => Assert.Empty(Faults(Wpf, markup));

    [Theory]
    [InlineData("""<DataGrid><DataGrid.Columns><DataGridTextColumn Header="{Binding Name, Source={x:Reference root}}" /></DataGrid.Columns></DataGrid>""")]
    [InlineData("""<DataGrid><DataGrid.Columns><DataGridTextColumn Header="Name" Binding="{Binding Name}" /></DataGrid.Columns></DataGrid>""")]
    [InlineData("""<Button><Button.ContextMenu><ContextMenu><MenuItem Command="{Binding Name}" /></ContextMenu></Button.ContextMenu></Button>""")]
    [InlineData("""<Button><Button.ToolTip><ToolTip><StackPanel><Border x:Name="box" /><Border Tag="{Binding Tag, ElementName=box}" /></StackPanel></ToolTip></Button.ToolTip></Button>""")]
    [InlineData("""<Button><Button.ContextMenu><ContextMenu><MenuItem Command="{Binding PlacementTarget.DataContext, RelativeSource={RelativeSource AncestorType=ContextMenu}}" /></ContextMenu></Button.ContextMenu></Button>""")]
    [InlineData("""<Border Tag="{Binding Name, ElementName=root}" />""")]
    [InlineData("""<TextBlock Text="{Binding Total, StringFormat=F2}" />""")]
    [InlineData("""<Label Content="{Binding Total}" ContentStringFormat="F2" />""")]
    [InlineData("""<Border Visibility="{Binding IsPaid, Converter={StaticResource Shown}}" />""")]
    [InlineData("""<Border Visibility="{Binding Name}" />""")]
    [InlineData("<Border BorderBrush=\"Red\">" + Triggered + "</Border>")]
    [InlineData("""<Border Background="Red" Style="{StaticResource Elsewhere}" />""")]
    public void Faults_ForAValueThatArrives_AreEmpty(string markup) => Assert.Empty(Faults(Wpf, markup));

    [Theory]
    [InlineData("""<Border><Border.Resources><Style x:Key="S" x:Shared="False" TargetType="Button"><Setter Property="Content"><Setter.Value><TextBlock /></Setter.Value></Setter></Style></Border.Resources></Border>""")]
    [InlineData("""<Border><Border.Resources><Style x:Key="S" TargetType="Button"><Setter Property="ToolTip"><Setter.Value><TextBlock /></Setter.Value></Setter></Style></Border.Resources></Border>""")]
    [InlineData("""<Border><Border.Resources><Style x:Key="S" TargetType="Button"><Setter Property="ContentTemplate"><Setter.Value><DataTemplate><TextBlock /></DataTemplate></Setter.Value></Setter></Style></Border.Resources></Border>""")]
    [InlineData("""<Button><Button.Style><Style TargetType="Button"><Setter Property="Content"><Setter.Value><TextBlock /></Setter.Value></Setter></Style></Button.Style></Button>""")]
    [InlineData("""<StackPanel><StackPanel.Resources><Path x:Key="Icon" /></StackPanel.Resources><Button Content="{StaticResource Icon}" /></StackPanel>""")]
    [InlineData("""<StackPanel><StackPanel.Resources><Path x:Key="Icon" x:Shared="False" /></StackPanel.Resources><Button Content="{StaticResource Icon}" /><Button Content="{StaticResource Icon}" /></StackPanel>""")]
    [InlineData("<Grid>" + TwoRows + """<Border Grid.Row="1" /></Grid>""")]
    [InlineData("""<Grid RowDefinitions="Auto,*"><Border Grid.Row="1" /></Grid>""")]
    [InlineData("""<Grid x:Name="Host"><Border Grid.Row="3" /></Grid>""")]
    [InlineData("""<Grid vm:GridRows.Count="4"><Border Grid.Row="3" /></Grid>""")]
    [InlineData("""<Border><Border.Resources><SolidColorBrush x:Key="Early" /></Border.Resources><Border Background="{StaticResource Early}" /></Border>""")]
    [InlineData("""<Border Background="{DynamicResource Late}"><Border.Resources><SolidColorBrush x:Key="Late" /></Border.Resources></Border>""")]
    [InlineData("""<Border><Border.Resources><Style x:Key="S" BasedOn="{StaticResource S}" /></Border.Resources></Border>""")]
    [InlineData("""<Grid><Grid.Resources><DataTemplate x:Key="T"><Border Background="{StaticResource Late}" /></DataTemplate><SolidColorBrush x:Key="Late" /></Grid.Resources></Grid>""")]
    public void Faults_ForAResourceOrCellThatResolves_AreEmpty(string markup) => Assert.Empty(Faults(Wpf, markup));

    [Theory]
    [InlineData("""<StackPanel><ListBox MaxHeight="300" ItemsSource="{Binding Orders}" /></StackPanel>""")]
    [InlineData("""<StackPanel><ListBox VirtualizingPanel.IsVirtualizing="False" ItemsSource="{Binding Orders}" /></StackPanel>""")]
    [InlineData("""<StackPanel Style="{StaticResource Row}"><ListBox ItemsSource="{Binding Orders}" /></StackPanel>""")]
    [InlineData("""<StackPanel Orientation="Horizontal"><ListBox ItemsSource="{Binding Orders}" /></StackPanel>""")]
    [InlineData("<Grid>" + TwoRows + """<ListBox Grid.Row="1" ItemsSource="{Binding Orders}" /></Grid>""")]
    [InlineData("""<StackPanel Orientation="Horizontal"><TextBlock TextWrapping="Wrap" MaxWidth="200" /></StackPanel>""")]
    [InlineData("""<StackPanel><TextBlock TextWrapping="Wrap" /></StackPanel>""")]
    [InlineData("""<Button AutomationProperties.Name="Close"><Path /></Button>""")]
    [InlineData("""<Button ToolTip="Close"><Path /></Button>""")]
    [InlineData("""<Button Style="{StaticResource Close}"><Path /></Button>""")]
    [InlineData("""<Button Content="Close" />""")]
    [InlineData("<Button><StackPanel><Path /><TextBlock Text=\"Close\" /></StackPanel></Button>")]
    public void Faults_ForALayoutThatIsBoundedOrNamed_AreEmpty(string markup) => Assert.Empty(Faults(Wpf, markup));

    [Theory]
    [InlineData("""<ListBox ItemsSource="{Binding Orders}"><ListBoxItem /></ListBox>""", "XAML006  ListBox has ItemsSource and 1 inline item(s), and that throws" + Items)]
    [InlineData("""<UserControl.Styles><Style Selector="Label"><Setter Property="Content"><Button /></Setter></Style></UserControl.Styles>""", "XAML012  Setter gives every element of the style the same Button, and a control has one parent - wrap the Button in a <Template>")]
    [InlineData("""<Grid RowDefinitions="Auto,*"><Border Grid.Row="2" /></Grid>""", "XAML013  Border is in Grid.Row 2, past the last of 2, so it lands on top of that one - add the RowDefinition, or correct the index")]
    [InlineData("<StackPanel>" + Themed + """<Border Background="{StaticResource Panel}" /></StackPanel>""", "XAML014  Border reads the theme key 'Panel' with StaticResource, which looks it up once and never follows the theme - use DynamicResource")]
    public void Faults_ForAvaloniaMarkupThatFailsAtRunTime_NameIt(string markup, string finding) =>
        Assert.Equal(["View.axaml:1  " + finding], Faults(Avalonia, markup, "View.axaml"));

    [Theory]
    [InlineData("""<StackPanel><ListBox ItemsSource="{Binding Orders}" /></StackPanel>""")]
    [InlineData("""<DataGrid ItemsSource="{Binding Orders}"><DataGridTextColumn /></DataGrid>""")]
    [InlineData("""<Label Content="{Binding Total, StringFormat=F2}" />""")]
    [InlineData("""<UserControl.Styles><Style Selector="Label"><Setter Property="Content"><Template><Button /></Template></Setter></Style></UserControl.Styles>""")]
    [InlineData("<StackPanel>" + Themed + """<Border Background="{DynamicResource Panel}" /></StackPanel>""")]
    [InlineData("<StackPanel>" + Themed + """<Border Background="{StaticResource Plain}" /></StackPanel>""")]
    public void Faults_ForAvaloniaMarkupThatWorks_AreEmpty(string markup) => Assert.Empty(Faults(Avalonia, markup, "View.axaml"));

    [Fact]
    public void Faults_ForABindReadOnceInWinUi_NameTheChangingProperty() => Assert.Equal(
        ["View.xaml:1  XAML017  TextBlock reads Watched.Name once, because x:Bind is OneTime unless it says otherwise - add Mode=OneWay, or Mode=OneTime when once is meant"],
        Faults(WinUi, """<TextBlock Text="{x:Bind Model.Name}" />"""));

    [Theory]
    [InlineData("""<TextBlock Text="{x:Bind Model.Fixed}" />""")]
    [InlineData("""<TextBlock Text="{x:Bind Model.Name, Mode=OneWay}" />""")]
    [InlineData("""<StackPanel x:DefaultBindMode="OneWay"><TextBlock Text="{x:Bind Model.Name}" /></StackPanel>""")]
    [InlineData("""<ListView><ListView.ItemTemplate><DataTemplate><TextBlock Text="{x:Bind Model.Name}" /></DataTemplate></ListView.ItemTemplate></ListView>""")]
    [InlineData("""<ListBox ItemsSource="{Binding Orders}"><ListBoxItem /></ListBox>""")]
    public void Faults_ForWinUiMarkupItCannotCallWrong_AreEmpty(string markup) => Assert.Empty(Faults(WinUi, markup));

    [Fact]
    public void Faults_ForALateKeyAnotherFileAlsoDeclares_AreEmpty()
    {
        File.WriteAllText(Path.Combine(directory.FullName, "App.xaml"), "<ResourceDictionary" + Presentation + Language + "><SolidColorBrush x:Key=\"Late\" /></ResourceDictionary>");

        Assert.Empty(Faults(Wpf, """<Border Background="{StaticResource Late}"><Border.Resources><SolidColorBrush x:Key="Late" /></Border.Resources></Border>"""));
    }

    [Theory]
    [InlineData("Microsoft.WinUI.dll", "wpf", "winui")]
    [InlineData("PresentationFramework.dll", "wpf", "wpf")]
    [InlineData("System.Xaml.dll", "wpf", "wpf")]
    [InlineData("PresentationFramework.dll", "avalonia", "avalonia")]
    public void DialectOf_ForAFileOnlyItsProjectCanPlace_ReadsTheReferences(string assembly, string declared, string expected)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "App",
            "App",
            LanguageNames.CSharp,
            metadataReferences: [MetadataReference.CreateFromImage(new byte[] { 0 }, filePath: assembly)]));

        Assert.Equal(expected, XamlOwners.DialectOf(declared, [project]));
    }

    private string[] Faults(string open, string markup, string path = "View.xaml")
    {
        var document = XamlDocument.Parse(path, open + markup + "</" + open[1..open.IndexOf(' ', StringComparison.Ordinal)] + ">").Value!;
        var page = new XamlPage(document, path)
        {
            Types = new([Compilation()]),
            Graph = new(XamlResourceGraph.Build(directory.FullName, new ParsedDocumentCache(), null)),
        };

        return [.. XamlFaults.Judge(page).Select(fault => fault.Render(path))];
    }

    private static CSharpCompilation Compilation()
    {
        var compilation = CSharpCompilation.Create(
            "xaml",
            [CSharpSyntaxTree.ParseText(Code, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
            new CodeRuleProbe(PolicyRule.XamlRules).References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));

        return compilation;
    }
}

public sealed class XamlPolicyGateTests : IDisposable
{
    private const string Reject = """{"policy":{"rules":{"xamlRules":{"action":"reject"}}}}""";

    private const string Broken = """<ListBox ItemsSource="{Binding Orders}"><ListBoxItem /></ListBox>""";

    private const string Sound = """<ListBox ItemsSource="{Binding Orders}" />""";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-xaml-policy-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task EvaluateAsync_ForMarkupThatIntroducesAFault_RejectsItWithTheFix()
    {
        var verdict = await VerdictAsync(Reject, View(Sound), View(Broken));

        var finding = Assert.Single(verdict.Rejected);
        Assert.True(verdict.Blocks);
        Assert.Equal(("TERSE171", 1, "ListBox"), (finding.Id, finding.Line, finding.Declaration));
        Assert.Equal("has ItemsSource and 1 inline item(s), and that throws", finding.Measured);
        Assert.Equal("keep ItemsSource or the inline items, not both", finding.Fix);
    }

    [Fact]
    public async Task EvaluateAsync_ForAFaultTheFileAlreadyHad_ChargesOnlyTheNewOne()
    {
        var held = await VerdictAsync(Reject, View(Broken), View(Broken + Sound));
        var added = await VerdictAsync(Reject, View(Broken), View(Broken + Broken));

        Assert.Empty(held.Rejected);
        Assert.Single(added.Rejected);
    }

    [Fact]
    public async Task EvaluateAsync_ForAnAdvisoryShapeUnderReject_OnlyWarns()
    {
        var verdict = await VerdictAsync(Reject, string.Empty, View("<StackPanel>" + Sound + "</StackPanel>"));

        Assert.False(verdict.Blocks);
        Assert.StartsWith("is bound to ItemsSource in a StackPanel", Assert.Single(verdict.Warned).Measured, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"policy":{"rules":{"xamlRules":false}}}""")]
    public async Task EvaluateAsync_WhereThePolicyDoesNotAskForIt_IsSilent(string policy) =>
        Assert.Empty((await VerdictAsync(policy, View(Sound), View(Broken))).Lines(dryRun: false));

    [Fact]
    public async Task EvaluateAsync_ForAnEditThatRepairsMalformedMarkup_ChargesNothing() =>
        Assert.Empty((await VerdictAsync(Reject, "<UserControl>", View(Broken))).Rejected);

    [Fact]
    public async Task EvaluateAsync_WhereThePolicyCannotBeRead_SaysSoOnAMarkupEdit() =>
        Assert.Contains("policy could not be read", Assert.Single((await VerdictAsync("{ not json", View(Sound), View(Broken))).Lines(dryRun: false)), StringComparison.Ordinal);

    private static string View(string markup) => """<UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">""" + markup + "</UserControl>";

    private async Task<PolicyVerdict> VerdictAsync(string policy, string before, string after)
    {
        Directory.CreateDirectory(Path.Combine(directory.FullName, ".git"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, TerseConfigFile.FileName), policy, TestContext.Current.CancellationToken);
        PolicyCache.Forget();

        return await TextPolicyGate.EvaluateAsync(null, [new PolicySource(Path.Combine(directory.FullName, "View.xaml"), before, after)], overridden: false, TestContext.Current.CancellationToken);
    }
}
