using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DeclaredPartsTests
{
    private const string Declared = "namespace Ui;\n\npublic partial class Card\n{\n#line (3,1)-(3,60) \"RAZOR\"\n    public string Title { get; set; } = string.Empty;\n\n#line default\n#line hidden\n}\n";
    private const string Rendered = "#pragma checksum \"RAZOR\" \"{8829d00f-11b8-4213-878b-770e8597ac16}\" \"00\"\nnamespace Ui;\n\npublic partial class Card\n{\n    private void BuildRenderTree() { }\n}\n";
    private const string CodeBehind = "namespace Ui;\n\npublic partial class Card\n{\n    public void Dispose() { }\n}\n";

    private const string Made = "namespace Ui;\n\npublic partial class Card\n{\n    public int Count() => 1;\n}\n";

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Solution")]
    private static extern void SetSolution(LoadedWorkspace workspace, Solution solution);

    [Theory]
    [InlineData("Card_razor.decl.g.cs,Card_razor.g.cs,Card.razor.cs")]
    [InlineData("Card_razor.g.cs,Card_razor.decl.g.cs,Card.razor.cs")]
    [InlineData("Card.razor.cs,Card_razor.g.cs,Card_razor.decl.g.cs")]
    public async Task TypeAsync_ForPartsInAnyOrder_ListsEveryMemberUnderItsFileWithTheRazorFileFirst(string order)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, order);

        var outline = await OutlineService.TypeAsync(loaded.Workspace, card, true, "short", TestContext.Current.CancellationToken);

        Assert.Equal(
            """
            1 types
            Card  class public  parts=2
            part Card.razor
              Card.Title  public string Title  :3-3
              Card.BuildRenderTree  private void BuildRenderTree()  :generated
            part Card.razor.cs:3-6
              Card.Dispose  public void Dispose()  :5-5
            """.ReplaceLineEndings("\n"),
            outline.Value);
        Assert.Equal("Card.razor:1:1", SymbolFormat.Location(loaded.Workspace.Root, card));
    }

    [Theory]
    [InlineData("Card_razor.decl.g.cs,Card_razor.g.cs,Card.razor.cs")]
    [InlineData("Card.razor.cs,Card_razor.g.cs,Card_razor.decl.g.cs")]
    public async Task TypeAsync_ForPartsAndAName_ListsOnlyThePartThatDeclaresIt(string order)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, order);

        var outline = await OutlineService.TypeAsync(loaded.Workspace, card, true, "short", TestContext.Current.CancellationToken, contains: "Dispose");

        Assert.Equal(
            "1 types\nCard  class public  parts=2\npart Card.razor.cs:3-6\n  Card.Dispose  public void Dispose()  :5-5\n  1 of 3 members",
            outline.Value);
    }

    [Fact]
    public async Task TypeAsync_ForAHandWrittenAndAGeneratedPart_ListsTheHandWrittenOneFirst()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, "Aaa.g.cs,Card.razor.cs");

        var outline = await OutlineService.TypeAsync(loaded.Workspace, card, true, "short", TestContext.Current.CancellationToken);

        Assert.NotNull(outline.Value);
        Assert.InRange(outline.Value.IndexOf("part Card.razor.cs:", StringComparison.Ordinal), 1, outline.Value.IndexOf("part Aaa.g.cs:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Card_razor.decl.g.cs,Card_razor.g.cs")]
    [InlineData("Card_razor.g.cs,Card_razor.decl.g.cs")]
    public async Task OfSymbolAsync_ForGeneratedParts_NamesTheRazorFileAndNoGeneratedOne(string order)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, order);
        var format = new SourceFormat(Verbose: false, Comments: true);

        var type = await SourceService.OfSymbolAsync(loaded.Workspace.Root, card, format, TestContext.Current.CancellationToken);
        var title = await SourceService.OfSymbolAsync(loaded.Workspace.Root, card.GetMembers("Title")[0], format, TestContext.Current.CancellationToken);

        Assert.StartsWith("Card.razor\n", type.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(".g.cs", type.Value, StringComparison.Ordinal);
        Assert.StartsWith("Card.razor:3-3\n", title.Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Made.g.cs")]
    [InlineData("obj/Made.cs")]
    public async Task OfSymbolAsync_ForAGeneratedPartBesideAWrittenOne_NamesItWithItsLength(string made)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, made + ",Card.razor.cs");

        var type = await SourceOfAsync(loaded.Workspace, card);
        var count = await SourceOfAsync(loaded.Workspace, card.GetMembers("Count")[0]);

        Assert.StartsWith("Card.razor.cs:3-6\n", type, StringComparison.Ordinal);
        Assert.Contains("public void Dispose()", type, StringComparison.Ordinal);
        Assert.EndsWith(made + ":3-6  generated, 4 line(s) not shown", type, StringComparison.Ordinal);
        Assert.DoesNotContain("Count()", type, StringComparison.Ordinal);
        Assert.StartsWith(made + ":5-5\n", count, StringComparison.Ordinal);
        Assert.Contains("public int Count() => 1;", count, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OfSymbolAsync_ForATypeOnlyGeneratorsDeclare_PrintsEveryPart()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var card = await CardAsync(loaded.Workspace, "Made.g.cs,Other.g.cs");

        var type = await SourceOfAsync(loaded.Workspace, card);

        Assert.Contains("public int Count() => 1;", type, StringComparison.Ordinal);
        Assert.Contains("public void Dispose()", type, StringComparison.Ordinal);
        Assert.DoesNotContain("not shown", type, StringComparison.Ordinal);
    }

    private static async Task<string> SourceOfAsync(LoadedWorkspace workspace, ISymbol symbol)
    {
        var source = await SourceService.OfSymbolAsync(workspace.Root, symbol, new SourceFormat(Verbose: false, Comments: true), TestContext.Current.CancellationToken);

        return Assert.IsType<string>(source.Value).Replace('\\', '/').TrimEnd();
    }

    private static async Task<INamedTypeSymbol> CardAsync(LoadedWorkspace workspace, string order)
    {
        var project = workspace.Solution.Projects.Single();

        foreach (var name in order.Split(','))
            project = project.AddDocument(name, TextOf(name, workspace.Root), filePath: Path.Combine(workspace.Root, name)).Project;

        SetSolution(workspace, project.Solution);

        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);
        var card = compilation?.GetTypeByMetadataName("Ui.Card");

        Assert.NotNull(card);

        return card;
    }

    private static string TextOf(string name, string root)
    {
        var text = name switch
        {
            "Card_razor.decl.g.cs" => Declared,
            "Card_razor.g.cs" => Rendered,
            "Made.g.cs" or "obj/Made.cs" => Made,
            _ => CodeBehind,
        };

        return text.Replace("RAZOR", Path.Combine(root, "Card.razor"), StringComparison.Ordinal);
    }
}
