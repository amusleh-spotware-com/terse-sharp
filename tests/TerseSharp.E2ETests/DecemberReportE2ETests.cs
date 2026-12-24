namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class DecemberReportE2ETests
{
    private const string Panel = "src/Fixture.Trading/Views/Panel.xaml";

    private const string PanelMarkup =
        "<UserControl xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\r\n"
        + "             xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\r\n"
        + "    <StackPanel x:Name=\"Host\">\r\n"
        + "        <TextBlock x:Name=\"First\"\r\n"
        + "                   Text=\"one\" />\r\n"
        + "        <Grid x:Name=\"Buttons\" />\r\n"
        + "    </StackPanel>\r\n"
        + "    <Border x:Name=\"Tight\"></Border>\r\n"
        + "</UserControl>\r\n";

    private const string ButtonsLine = "        <Grid x:Name=\"Buttons\" />\r\n";

    private const string Link = "<TextBlock x:Name=\"Resend\">\n  <Hyperlink />\n</TextBlock>";

    private const string LinkLines = "        <TextBlock x:Name=\"Resend\">\r\n          <Hyperlink />\r\n        </TextBlock>\r\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task XamlRemoveElement_ForAnElementOnItsOwnLine_TakesTheWholeLineWithIt() =>
        Assert.Equal(
            PanelMarkup.Replace(ButtonsLine, string.Empty, StringComparison.Ordinal),
            await EditedPanelAsync("xaml_remove_element", new() { ["target"] = "#Buttons" }));

    [Theory]
    [InlineData("last", "#Host", ButtonsLine + LinkLines)]
    [InlineData("before", "#Buttons", LinkLines + ButtonsLine)]
    [InlineData("after", "#Buttons", ButtonsLine + LinkLines)]
    public async Task XamlAddElement_AtEveryPlacement_IndentsLikeItsSiblingsAndKeepsEachTagOnItsOwnLine(string position, string target, string expected) =>
        Assert.Equal(
            PanelMarkup.Replace(ButtonsLine, expected, StringComparison.Ordinal),
            await EditedPanelAsync("xaml_add_element", new() { ["target"] = target, ["markup"] = Link, ["position"] = position }));

    [Fact]
    public async Task XamlAddElement_First_LandsAboveTheFirstChildOnItsOwnLines()
    {
        const string Opening = "    <StackPanel x:Name=\"Host\">\r\n";

        Assert.Equal(
            PanelMarkup.Replace(Opening, Opening + LinkLines, StringComparison.Ordinal),
            await EditedPanelAsync("xaml_add_element", new() { ["target"] = "#Host", ["markup"] = Link, ["position"] = "first" }));
    }

    [Fact]
    public async Task XamlAddElement_IntoAnElementWrittenOnOneLine_OpensItWithTheClosingTagOnItsOwnLine() =>
        Assert.Equal(
            PanelMarkup.Replace(
                "    <Border x:Name=\"Tight\"></Border>\r\n",
                "    <Border x:Name=\"Tight\">\r\n        <Grid />\r\n    </Border>\r\n",
                StringComparison.Ordinal),
            await EditedPanelAsync("xaml_add_element", new() { ["target"] = "#Tight", ["markup"] = "<Grid />" }));

    [Fact]
    public async Task XamlAddElement_ForMarkupCopiedAtTheFilesDepth_DoesNotIndentItTwice() =>
        Assert.Equal(
            PanelMarkup.Replace(ButtonsLine, ButtonsLine + LinkLines, StringComparison.Ordinal),
            await EditedPanelAsync("xaml_add_element", new() { ["target"] = "#Host", ["markup"] = LinkLines.TrimStart() }));

    [Fact]
    public async Task XamlSetProperty_InATagWithOneAttributePerLine_AddsTheNewOneOnItsOwnAlignedLine() =>
        Assert.Equal(
            PanelMarkup.Replace(
                "                   Text=\"one\" />",
                "                   Text=\"one\"\r\n                   Tag=\"two\" />",
                StringComparison.Ordinal),
            await EditedPanelAsync("xaml_set_property", new() { ["target"] = "#First", ["property"] = "Tag", ["value"] = "two" }));

    [Fact]
    public async Task Gate_OverResourceAndXamlGlobs_RunsTheirValidatorsAndAnswersTheirVerdict()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, FieldReportE2ETests.CommittedAsync);
        var paths = new[] { "src/Fixture.Trading/Strings*.resx", "src/Fixture.Trading/Views/OrderView.xaml" };

        var untouched = await solution.CallAsync("gate", new() { ["paths"] = paths });
        var whole = await solution.CallAsync("gate", new() { ["paths"] = paths, ["baseRef"] = "" });
        await solution.CallAsync("resx_set", new() { ["path"] = "src/Fixture.Trading/Strings.resx", ["key"] = "Fresh_Key", ["value"] = "Fresh" });
        var added = await solution.CallAsync("gate", new() { ["paths"] = paths });

        Assert.StartsWith("clean  validated=4 (resx_validate 3, xaml_validate 1)", untouched, StringComparison.Ordinal);
        Assert.Contains("preExisting=", untouched, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=4", whole, StringComparison.Ordinal);
        Assert.Contains("RESX002", whole, StringComparison.Ordinal);
        Assert.Contains("XAML003", whole, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=4", added, StringComparison.Ordinal);
        Assert.Contains("Fresh_Key", added, StringComparison.Ordinal);
        Assert.DoesNotContain("XAML003", added, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gate_ForMarkupItCannotReadOrThatIsNewOrSitsBesideCSharp_NeverAnswersClean()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, FieldReportE2ETests.CommittedAsync);
        var strings = Path.Combine(solution.ProjectDirectory, "Strings.resx");
        var text = await File.ReadAllTextAsync(strings, Token);

        await File.WriteAllTextAsync(Path.Combine(solution.ProjectDirectory, "Strings.es.resx"), "<root>\n  <data name=\"Caption_Submit\" xml:space=\"preserve\">\n    <value>Enviar</value>\n  </data>\n</root>\n", Token);
        await File.WriteAllTextAsync(Path.Combine(solution.ProjectDirectory, "Views", "Broken.xaml"), "<Grid><Button></Grid>", Token);
        var culture = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/Strings.es.resx" });
        var folder = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading", ["dryRun"] = true });
        var changed = await solution.CallAsync("gate", new() { ["dryRun"] = true });
        await File.WriteAllTextAsync(strings, text.Replace("<root>", "<root><", StringComparison.Ordinal), Token);
        var malformed = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/Strings.resx" });
        var beside = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/Strings.fr.resx" });

        Assert.StartsWith("FAILED  validated=1", culture, StringComparison.Ordinal);
        Assert.Contains("RESX001", culture, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=2", folder, StringComparison.Ordinal);
        Assert.Contains("XAML000", folder, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=2", changed, StringComparison.Ordinal);
        Assert.StartsWith("FAILED  validated=1", malformed, StringComparison.Ordinal);
        Assert.Contains("RESX000", malformed, StringComparison.Ordinal);
        Assert.Contains("RESX000", beside, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("first")]
    [InlineData("last")]
    [InlineData("after")]
    public async Task XamlAddElement_AroundASelfClosingChildOfTheSameType_FindsTheRightClosingTag(string position)
    {
        const string Outer = "    <Grid>\r\n        <Grid x:Name=\"B\" Tag=\"a > b\">\r\n            <Grid />\r\n        </Grid>\r\n    </Grid>\r\n";
        const string Added = "<Button />\r\n";
        var expected = position switch
        {
            "first" => Outer.Replace("b\">\r\n", "b\">\r\n            " + Added, StringComparison.Ordinal),
            "last" => Outer.Replace("<Grid />\r\n", "<Grid />\r\n            " + Added, StringComparison.Ordinal),
            _ => Outer.Replace("\r\n    </Grid>", "\r\n        " + Added + "    </Grid>", StringComparison.Ordinal),
        };
        var source = PanelMarkup.Replace(ButtonsLine, Outer, StringComparison.Ordinal);

        Assert.Equal(
            source.Replace(Outer, expected, StringComparison.Ordinal),
            await EditedPanelAsync("xaml_add_element", new() { ["target"] = "#B", ["markup"] = "<Button />", ["position"] = position }, source));
    }

    [Fact]
    public async Task WriteText_CreatingAFileAnotherProjectAlsoGlobs_StillReloadsSoThatProjectSeesIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, SharedFolderAsync);

        await solution.CallAsync("write_text", new() { ["path"] = "src/Fixture.Trading/Shared/Second.cs", ["content"] = "namespace Shared;\n\npublic sealed class Second;\n" });
        await Task.Delay(TimeSpan.FromSeconds(3), Token);
        var used = await solution.CallAsync("write_text", new() { ["path"] = "src/Unrelated/Lonely.cs", ["content"] = "namespace Unrelated;\n\npublic sealed class Lonely\n{\n    public Shared.Second Value { get; } = new();\n}\n" });

        Assert.Contains("changedLines=", used, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", used, StringComparison.Ordinal);
        Assert.DoesNotContain("UNRESOLVED", used, StringComparison.Ordinal);
    }

    private static async Task SharedFolderAsync(string root)
    {
        var shared = Directory.CreateDirectory(Path.Combine(root, "src", "Fixture.Trading", "Shared")).FullName;

        await UnrelatedProjectAsync(root);
        await File.WriteAllTextAsync(Path.Combine(shared, "First.cs"), "namespace Shared;\n\npublic sealed class First;\n", Token);
        await File.WriteAllTextAsync(
            Path.Combine(root, "src", "Unrelated", "Unrelated.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Compile Include=\"../Fixture.Trading/Shared/**/*.cs\" />\n  </ItemGroup>\n</Project>\n",
            Token);
    }

    [Fact]
    public async Task Gate_ForANameTheChangeOnlySharesALineWith_CountsItPreExistingAndStillReportsANewOne()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, ManagedAsync);
        var held = Path.Combine(solution.ProjectDirectory, "FeedManager.cs");

        await File.WriteAllTextAsync(held, "namespace Fixture.Trading;\n\npublic sealed class FeedManager : IFeedRole;\n", Token);
        await File.WriteAllTextAsync(Path.Combine(solution.ProjectDirectory, "QuoteManager.cs"), "namespace Fixture.Trading;\n\npublic sealed class QuoteManager;\n", Token);
        var kept = await solution.CallAsync("gate", new() { ["path"] = "src/Fixture.Trading/FeedManager.cs", ["dryRun"] = true });
        var fresh = await solution.CallAsync("analyze", new() { ["path"] = "src/Fixture.Trading/QuoteManager.cs", ["baseRef"] = "HEAD" });

        Assert.DoesNotContain("TERSE106", kept, StringComparison.Ordinal);
        Assert.Contains("preExisting=", kept, StringComparison.Ordinal);
        Assert.Contains("TERSE106", fresh, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditBesideErrorsTheGreenBuildDoesNotHave_LabelsThemPhantomAndNamesTheirId()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, GeneratedAtBuildAsync);
        var edit = new Dictionary<string, object?> { ["symbolId"] = "OrderService.Unused", ["body"] = "=> 9" };

        var before = await solution.CallAsync("replace_symbol_body", edit);
        var built = await solution.CallAsync("build", new() { ["project"] = "Fixture.Trading" });
        edit["body"] = "=> 10";
        var after = await solution.CallAsync("replace_symbol_body", edit);
        edit["body"] = "=> 11";
        var again = await solution.CallAsync("replace_symbol_body", edit);
        await File.WriteAllTextAsync(Path.Combine(solution.ProjectDirectory, "greet.proto"), "syntax = \"proto3\";\n", Token);
        await Task.Delay(TimeSpan.FromSeconds(3), Token);
        edit["body"] = "=> 12";
        var disturbed = await solution.CallAsync("replace_symbol_body", edit);

        Assert.Contains("AtBuildReader.cs 1 CS0103", before, StringComparison.Ordinal);
        Assert.DoesNotContain("PHANTOM", before, StringComparison.Ordinal);
        Assert.StartsWith("build ok", built, StringComparison.Ordinal);
        Assert.Contains("PHANTOM", after, StringComparison.Ordinal);
        Assert.Contains("PHANTOM", again, StringComparison.Ordinal);
        Assert.Contains("in scope", disturbed, StringComparison.Ordinal);
        Assert.DoesNotContain("PHANTOM", disturbed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResxRename_OfAKeyTheDesignerExposes_RenamesItsAccessorAndLookupToo()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token);

        var renamed = await solution.CallAsync("resx_rename", new() { ["path"] = "src/Fixture.Trading/Strings.resx", ["key"] = "Caption_Submit", ["newKey"] = "Caption_Send" });
        var designer = await File.ReadAllTextAsync(Path.Combine(solution.ProjectDirectory, "Strings.Designer.cs"), Token);

        Assert.Contains("public static string Caption_Send => Manager.GetString(\"Caption_Send\", CultureInfo.CurrentUICulture)", designer, StringComparison.Ordinal);
        Assert.DoesNotContain("Caption_Submit", designer, StringComparison.Ordinal);
        Assert.Contains("Caption_Count", designer, StringComparison.Ordinal);
        Assert.DoesNotContain("designerStale", renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResxUsages_OnAColdLoad_CompilesOnlyTheProjectsThatCanNameTheKey()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, UnrelatedProjectAsync);

        await solution.CallAsync("load_workspace", new() { ["path"] = solution.SolutionPath, ["reload"] = true });
        var exposed = await solution.CallAsync("resx_usages", new() { ["key"] = "Caption_Submit" });

        Assert.Contains("EXACT", exposed, StringComparison.Ordinal);
        Assert.Matches("[12] more of 3 projects", exposed);
    }

    private static async Task UnrelatedProjectAsync(string root)
    {
        var project = Directory.CreateDirectory(Path.Combine(root, "src", "Unrelated")).FullName;

        await File.WriteAllTextAsync(Path.Combine(project, "Unrelated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n", Token);
        await File.WriteAllTextAsync(Path.Combine(project, "Lonely.cs"), "namespace Unrelated;\n\npublic sealed class Lonely;\n", Token);
        await File.WriteAllTextAsync(
            Path.Combine(root, "FixtureSolution.slnx"),
            "<Solution>\n  <Project Path=\"src/Fixture.Trading/Fixture.Trading.csproj\" />\n  <Project Path=\"src/Unrelated/Unrelated.csproj\" />\n  <Project Path=\"tests/Fixture.Trading.Tests/Fixture.Trading.Tests.csproj\" />\n</Solution>\n",
            Token);
    }

    [Fact]
    public async Task FindImplementations_ByAGenericMetadataName_ResolvesTheArityItNames()
    {
        await using var solution = await TerseTempSolution.StartAsync(
            watch: true,
            Token,
            static root => File.WriteAllTextAsync(
                Path.Combine(root, "src", "Fixture.Trading", "Making.cs"),
                "namespace Fixture.Trading.Making;\n\npublic interface IMaker<TOut>;\n\npublic interface IMaker<TIn, TOut>;\n\npublic sealed class PairMaker : IMaker<int, string>;\n\npublic sealed class LoneMaker : IMaker<int>;\n",
                Token));

        var qualified = await solution.CallAsync("find_implementations", new() { ["symbolId"] = "Fixture.Trading.Making.IMaker`2" });
        var brief = await solution.CallAsync("find_implementations", new() { ["symbolId"] = "IMaker`1" });

        Assert.Contains("PairMaker", qualified, StringComparison.Ordinal);
        Assert.DoesNotContain("LoneMaker", qualified, StringComparison.Ordinal);
        Assert.Contains("LoneMaker", brief, StringComparison.Ordinal);
        Assert.DoesNotContain("PairMaker", brief, StringComparison.Ordinal);
    }

    private static async Task<string> EditedPanelAsync(string tool, Dictionary<string, object?> arguments, string markup = PanelMarkup)
    {
        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            Token,
            root => File.WriteAllTextAsync(Path.Combine(root, Panel), markup, Token));
        arguments["path"] = Panel;

        Assert.Contains("changedLines=", await solution.CallAsync(tool, arguments), StringComparison.Ordinal);

        return await File.ReadAllTextAsync(Path.Combine(solution.Root, Panel), Token);
    }

    private static async Task ManagedAsync(string root)
    {
        var project = Path.Combine(root, "src", "Fixture.Trading");

        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), "{\"policy\":{}}\n", Token);
        await File.WriteAllTextAsync(Path.Combine(project, "FeedManager.cs"), "namespace Fixture.Trading;\n\npublic sealed class FeedManager;\n", Token);
        await File.WriteAllTextAsync(Path.Combine(project, "IFeedRole.cs"), "namespace Fixture.Trading;\n\npublic interface IFeedRole;\n", Token);
        await FieldReportE2ETests.CommittedAsync(root);
    }

    private static async Task GeneratedAtBuildAsync(string root)
    {
        var project = Path.Combine(root, "src", "Fixture.Trading");
        var file = Path.Combine(project, "Fixture.Trading.csproj");
        var text = await File.ReadAllTextAsync(file, Token);
        const string Target = """
              <Target Name="EmitAtBuild" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' != 'true'">
                <WriteLinesToFile File="$(IntermediateOutputPath)AtBuild.cs" Lines="namespace Fixture.Trading%3B internal static class AtBuild { public const int Value = 1%3B }" Overwrite="true" />
                <ItemGroup><Compile Include="$(IntermediateOutputPath)AtBuild.cs" /></ItemGroup>
              </Target>
            </Project>
            """;

        await File.WriteAllTextAsync(file, text.Replace("</Project>", Target, StringComparison.Ordinal), Token);
        await File.WriteAllTextAsync(Path.Combine(project, "AtBuildReader.cs"), "namespace Fixture.Trading;\n\ninternal static class AtBuildReader\n{\n    public static int Read() => AtBuild.Value;\n}\n", Token);
    }
}
