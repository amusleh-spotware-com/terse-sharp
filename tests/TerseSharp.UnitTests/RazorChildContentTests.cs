using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorChildContentTests
{
    private const string Library = """
        using System;
        namespace Microsoft.AspNetCore.Components
        {
            public interface IComponent { }
            public sealed class ParameterAttribute : Attribute { }
            public sealed class EditorRequiredAttribute : Attribute { }
            public delegate void RenderFragment(object builder);
            public delegate RenderFragment RenderFragment<TValue>(TValue value);
        }
        namespace Fixture
        {
            using Microsoft.AspNetCore.Components;
            public class Framed : IComponent
            {
                [Parameter] public RenderFragment Header { get; set; }
                [Parameter] public RenderFragment<int> Row { get; set; }
                [Parameter] public string Title { get; set; }
                public RenderFragment Plain { get; set; }
            }
            public sealed class Panel : Framed
            {
                [Parameter, EditorRequired] public RenderFragment ChildContent { get; set; }
                [Parameter, EditorRequired] public RenderFragment<int> Footer { get; set; }
                [Parameter, EditorRequired] public string Name { get; set; }
            }
        }
        """;

    [Theory]
    [InlineData("<Panel><Footer /></Panel>", "Panel")]
    [InlineData("<Panel><Header /></Panel>", "Panel")]
    [InlineData("<Panel>\n    <Row Context=\"row\">@row</Row>\n</Panel>", "Panel")]
    [InlineData("<Panel><Header>a</Header></Panel><Panel><Footer /></Panel>", "Panel,Panel")]
    [InlineData("<Panel><Title /></Panel>", "Panel,Title")]
    [InlineData("<Panel><Plain /></Panel>", "Panel,Plain")]
    [InlineData("<Panel><Unlisted /></Panel>", "Panel,Unlisted")]
    [InlineData("<Panel><Header><Footer /></Header></Panel>", "Panel,Footer")]
    [InlineData("<Panel><div><Header /></div></Panel>", "Panel,Header")]
    [InlineData("<Panel></Panel><Header />", "Panel,Header")]
    public void Components_ForATagThatNamesAParameterOfItsDirectParent_LeaveItOut(string markup, string expected) =>
        Assert.Equal(expected, string.Join(',', Content(markup).Components.Select(static element => element.TagName)));

    [Theory]
    [InlineData("<Panel />", "ChildContent,Footer,Name")]
    [InlineData("<Panel Name=\"a\">text</Panel>", "Footer")]
    [InlineData("<Panel Name=\"a\">@Body</Panel>", "Footer")]
    [InlineData("<Panel Name=\"a\"><p>b</p></Panel>", "Footer")]
    [InlineData("<Panel Name=\"a\">\n    <Footer />\n</Panel>", "ChildContent")]
    [InlineData("<Panel Name=\"a\"><Footer /><ChildContent>b</ChildContent></Panel>", "")]
    [InlineData("<Panel Name=\"a\"> @* note *@ <!-- note --> </Panel>", "ChildContent,Footer")]
    [InlineData("<Panel Footer=\"@row\"><Name>a</Name></Panel>", "Name")]
    [InlineData("<Panel @bind-Name=\"a\" Footer=\"@row\">b</Panel>", "")]
    [InlineData("<Panel @bind-Name:get=\"a\" @bind-Name:set=\"b\" Footer=\"@row\">c</Panel>", "")]
    [InlineData("<Panel @attributes=\"all\" />", "")]
    [InlineData("<Panel @bind-Title=\"a\" Footer=\"@row\">b</Panel>", "Name")]
    public void Missing_ForAComponent_CountsChildElementsAndInnerMarkupAsSet(string markup, string expected)
    {
        var content = Content(markup);
        var panel = content.Tags.Document.Elements[0];
        var missing = content.Missing(panel, RazorSemantics.Describe(content.Tags.TypeOf(panel)!));

        Assert.Equal(expected, string.Join(',', missing.Select(static parameter => parameter.Name)));
    }

    private static RazorChildContent Content(string markup)
    {
        var compilation = CSharpCompilation.Create(
            "content",
            [CSharpSyntaxTree.ParseText(Library, cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));

        return new RazorChildContent(new RazorTags(RazorDocument.Parse("Sample.razor", markup), compilation, ["Fixture"]));
    }
}
