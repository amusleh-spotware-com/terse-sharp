using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorValidationRuleTests
{
    private const string Fields = "Entry entry = new(); void Save() { } ";

    private const string Posted = "[SupplyParameterFromForm] public Entry? Posted { get; set; } ";

    private const string Title = "[Parameter] public string? Title { get; set; } ";

    private const string Box = "ElementReference box; ";

    [Theory]
    [InlineData("@page \"/a/{Id:int}\"", "[Parameter] public string Id { get; set; } = \"\";", "RZR011  Sample.razor:1  Id  ROUTE_TYPE  the route passes int, Id is string - InvalidOperationException on navigation")]
    [InlineData("@page \"/a/{id}\"", "[Parameter] public int Id { get; set; }", "RZR011  Sample.razor:1  id  ROUTE_TYPE  the route passes string, Id is int - InvalidOperationException on navigation")]
    [InlineData("@page \"/a/{Name}\"", "public string Name { get; set; } = \"\";", "RZR011  Sample.razor:1  Name  NOT_A_PARAMETER  the route sets Name, which has no [Parameter] - InvalidOperationException on navigation")]
    [InlineData("<EditForm Model=\"entry\" EditContext=\"form\" />", Fields + "EditContext? form = null;", "RZR012  Sample.razor:1  EditForm  FORM_SOURCE  has both Model and EditContext, it takes exactly one - InvalidOperationException at render")]
    [InlineData("\n<EditForm />", "", "RZR012  Sample.razor:2  EditForm  FORM_SOURCE  has neither Model nor EditContext, it takes exactly one - InvalidOperationException at render")]
    [InlineData("<EditForm Model=\"new Entry()\" />", "", "RZR013  Sample.razor:1  EditForm.Model  NEW_MODEL  creates a new model on every render, so the input is lost - keep it in a field")]
    [InlineData("<EditForm Model=\"entry\" />", Fields + Posted, "RZR014  Sample.razor:1  EditForm  UNNAMED_FORM  a statically rendered form is posted by name, so this one answers 400 - add FormName")]
    [InlineData("<form method=\"post\" @onsubmit=\"Save\"></form>", Fields + Posted, "RZR014  Sample.razor:1  form  UNNAMED_FORM  a statically rendered form is posted by name, so this one answers 400 - add @formname")]
    [InlineData("<form method=\"post\" @formname=\"a\"></form>", "", "RZR014  Sample.razor:1  form  MISSING_ANTIFORGERY  a plain form carries no antiforgery token, so the post answers 400 - add <AntiforgeryToken /> inside it")]
    [InlineData("<EditForm Model=\"entry\"><p><button @onclick=\"Save\">a</button></p></EditForm>", Fields, "RZR015  Sample.razor:1  button  SUBMITS  a button without type submits the form as well as running @onclick - add type=\"button\"")]
    [InlineData("<input @ref=\"box\" />", Box + "protected override void OnInitialized() => box.FocusAsync();", "RZR016  Sample.razor:1  @ref box  READ_TOO_EARLY  OnInitialized uses it before the first render sets it - use it in OnAfterRenderAsync")]
    [InlineData("<EditForm Model=\"entry\" OnValidSubmit=\"Save\"><InputText /></EditForm>", "Ruled entry = new(); void Save() { }", "RZR017  Sample.razor:1  EditForm.Model  MISSING_VALIDATOR  Ruled.Name has a validation attribute that nothing checks - add <DataAnnotationsValidator /> inside the form")]
    [InlineData("<input @bind=\"Title\" />", Title, "RZR018  Sample.razor:1  @bind  BINDS_PARAMETER  writes the component's own parameter Title, and the parent's next render puts the old value back - bind a private field")]
    [InlineData("<p></p>", "Task Load() => Task.Run(() => { StateHasChanged(); });", "RZR019  Sample.razor:1  Sample  COMPONENT_CODE  calls StateHasChanged from Task.Run, off the renderer's thread - InvokeAsync(StateHasChanged)")]
    public void Findings_ForMarkupThatFailsInTheBrowser_NameIt(string markup, string code, string finding) =>
        Assert.Equal([finding], Findings(markup, code));

    [Theory]
    [InlineData("@page \"/a/{Id:int}\"", "[Parameter] public int Id { get; set; }")]
    [InlineData("@page \"/a/{id:int?}\"", "[Parameter] public int? Id { get; set; }")]
    [InlineData("@page \"/a/{*Rest}\"", "[Parameter] public string? Rest { get; set; }")]
    [InlineData("@page \"/a/{Id:min(1)}\"", "[Parameter] public string? Id { get; set; }")]
    [InlineData("@page \"/a/{Id:int}\"", "[Parameter] public object? Id { get; set; }")]
    [InlineData("@page \"/a/{Id:int}\"", "[Parameter] public string? Id { get; set; } public override Task SetParametersAsync(object parameters) => Task.CompletedTask;")]
    [InlineData("@page \"/a/{Name}\"", "public string? Name { get; set; } [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Rest { get; set; }")]
    [InlineData("@page \"/a\"\n<input @bind=\"Title\" />", Title)]
    public void Findings_ForARouteTheComponentTakes_AreEmpty(string markup, string code) => Assert.Empty(Findings(markup, code));

    [Theory]
    [InlineData("<EditForm Model=\"entry\" />", "")]
    [InlineData("<EditForm @attributes=\"all\" />", "Dictionary<string, object> all = [];")]
    [InlineData("<EditForm Model=\"entry\" FormName=\"a\" />", Posted)]
    [InlineData("<EditForm Model=\"entry\" method=\"get\" />", Posted)]
    [InlineData("@rendermode InteractiveServer\n<EditForm Model=\"entry\" />", Posted)]
    [InlineData("<form method=\"post\" action=\"/logout\"></form>", Posted)]
    [InlineData("<form method=\"post\" @formname=\"a\"><AntiforgeryToken /></form>", "")]
    [InlineData("<form method=\"post\" @formname=\"a\"><Fields /></form>", "")]
    [InlineData("@attribute [RequireAntiforgeryToken(required: false)]\n<form method=\"post\" @formname=\"a\"></form>", "")]
    [InlineData("<EditForm Model=\"entry\"><button type=\"button\" @onclick=\"Save\">a</button></EditForm>", "")]
    [InlineData("<EditForm Model=\"entry\"><button @onclick=\"Save\" @onclick:preventDefault>a</button></EditForm>", "")]
    [InlineData("<div><button @onclick=\"Save\">a</button></div>", "")]
    public void Findings_ForAFormThatPosts_AreEmpty(string markup, string code) => Assert.Empty(Findings(markup, Fields + code));

    [Theory]
    [InlineData("Ruled", "<DataAnnotationsValidator />")]
    [InlineData("Ruled", "<FluentValidationValidator />")]
    [InlineData("Ruled", "<Fields />")]
    [InlineData("Shown", "<InputText />")]
    [InlineData("Entry", "<InputText />")]
    public void Findings_ForAFormWithNothingUnchecked_AreEmpty(string model, string inside) =>
        Assert.Empty(Findings("<EditForm Model=\"entry\" OnValidSubmit=\"Save\">" + inside + "</EditForm>", model + " entry = new(); void Save() { }"));

    [Theory]
    [InlineData("<input @ref=\"box\" />", Box + "protected override void OnAfterRender(bool firstRender) => box.FocusAsync();")]
    [InlineData("<input @ref=\"box\" />", Box + "protected override async Task OnInitializedAsync() { await Task.Yield(); await box.FocusAsync(); }")]
    [InlineData("<input @ref=\"box\" />", Box + "bool ready = false; protected override void OnInitialized() { if (ready) box.FocusAsync(); }")]
    [InlineData("<input @bind=\"text\" />", "string text = \"\";")]
    [InlineData("<input @bind=\"Title\" />", Title + "[Parameter] public EventCallback<string> TitleChanged { get; set; }")]
    [InlineData("<p></p>", "Task Load() => Task.Run(() => InvokeAsync(StateHasChanged));")]
    public void Findings_ForAReferenceOrBindingThatWorks_AreEmpty(string markup, string code) => Assert.Empty(Findings(markup, code));

    private static string[] Findings(string markup, string code)
    {
        var compilation = Compilation(code);

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));

        var tags = new RazorTags(RazorDocument.Parse("Sample.razor", markup), compilation, ["Microsoft.AspNetCore.Components.Forms"]);
        var page = new RazorValidationPage(tags, "Sample.razor", compilation.GetTypeByMetadataName("Fixture.Sample"));

        return [.. page.Findings(TestContext.Current.CancellationToken).Select(static finding => finding.Render())];
    }

    private static CSharpCompilation Compilation(string code) => CSharpCompilation.Create(
        "razor",
        [Parsed(BlazorStubs.Usings, "Usings.cs"), Parsed(BlazorStubs.Types, "Types.cs"), Parsed("namespace Fixture;\npublic partial class Sample : ComponentBase\n{\n#line 1 \"Sample.razor\"\n" + code + "\n#line default\n}\n", "Sample_razor.g.cs")],
        new CodeRuleProbe(PolicyRule.Blazor).References,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static SyntaxTree Parsed(string source, string path) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), path, cancellationToken: TestContext.Current.CancellationToken);
}
