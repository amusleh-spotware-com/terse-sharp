namespace TerseSharp.E2ETests;

public sealed class RazorFaultsE2ETests(RazorFaultServer server) : IClassFixture<RazorFaultServer>
{
    internal const string Faults = """
        @using Microsoft.AspNetCore.Components.Forms

        <EditForm Model="new Entry()" EditContext="context" />
        <EditForm Model="entry" OnValidSubmit="Save">
            <button @onclick="Save">Save</button>
        </EditForm>
        <form method="post" @formname="plain" @onsubmit="Save"></form>
        <input @ref="box" @bind="Title" />
        @for (var i = 0; i < 3; i++)
        {
            <button @key="Guid.NewGuid()" @onclick="() => Select(i)">@i</button>
        }
        @((MarkupString)Title)
        @code {
            [Parameter]
            public string Title { get; set; } = "";
            private ElementReference box;
            private EditContext? context;
            private readonly Entry entry = new();
            private System.Threading.Timer? timer;
            private int chosen;
            protected override void OnInitialized()
            {
                _ = box.FocusAsync();
                timer = new System.Threading.Timer(_ => StateHasChanged(), null, 0, 1000);
            }
            protected override void OnAfterRender(bool firstRender) => StateHasChanged();
            private void Select(int index) => chosen = index;
            private void Save() => Title = "saved";
            public void Dispose() => timer?.Dispose();
            public sealed class Entry
            {
                [System.ComponentModel.DataAnnotations.Required]
                public string Name { get; set; } = "";
            }
        }
        """;

    internal const string Routed = """
        @page "/routed/{id:int}/{name}"
        @attribute [Microsoft.AspNetCore.Authorization.Authorize]
        @code {
            [Parameter]
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
        }
        """;

    internal const string Secured = """
        @attribute [Microsoft.AspNetCore.Authorization.Authorize]
        <p>secret</p>
        """;

    internal const string Guarded = """
        @using Microsoft.AspNetCore.Components.Authorization
        @using Microsoft.AspNetCore.Components.Routing
        <Router AppAssembly="typeof(Guarded).Assembly">
            <Found Context="routeData">
                <AuthorizeRouteView RouteData="routeData">
                    <NotAuthorized><p>no</p></NotAuthorized>
                </AuthorizeRouteView>
            </Found>
        </Router>
        <AuthorizeView>
            <Authorized><Unlisted /></Authorized>
        </AuthorizeView>
        <Router AppAssembly="typeof(Guarded).Assembly" />
        """;

    [Theory]
    [InlineData("RZR012", 3, "FORM_SOURCE")]
    [InlineData("RZR013", 3, "NEW_MODEL")]
    [InlineData("RZR017", 4, "Entry.Name has a validation attribute that nothing checks")]
    [InlineData("RZR015", 5, "SUBMITS")]
    [InlineData("RZR014", 7, "MISSING_ANTIFORGERY")]
    [InlineData("RZR016", 8, "OnInitialized uses it before the first render sets it")]
    [InlineData("RZR018", 8, "writes the component's own parameter Title")]
    [InlineData("RZR019", 11, "the key Guid.NewGuid() is new on every render")]
    [InlineData("RZR019", 11, "captures the loop counter i")]
    [InlineData("RZR019", 13, "MarkupString writes Title to the page as HTML")]
    [InlineData("RZR019", 25, "calls StateHasChanged from a System.Threading.Timer callback")]
    [InlineData("RZR019", 27, "calls StateHasChanged after every render")]
    [InlineData("RZR019", 29, "writes its own parameter Title")]
    [InlineData("RZR019", 30, "Faults.Dispose is never called")]
    public async Task RazorValidate_OverAFaultyComponent_ReportsEachFaultAtItsLine(string code, int line, string detail) =>
        Assert.Contains(await LinesAsync("Faults.razor"), found => IsAt(found, code, "Faults.razor", line) && found.Contains(detail, StringComparison.Ordinal));

    [Fact]
    public async Task RazorValidate_OverARoutedPage_ReportsBothSegmentsAndAcceptsItsAuthorize()
    {
        var lines = await LinesAsync("Routed.razor");

        Assert.Equal(2, lines.Count(static found => found.StartsWith("RZR", StringComparison.Ordinal)));
        Assert.Contains(lines, static found => IsAt(found, "RZR011", "Routed.razor", 1) && found.Contains("the route passes int, Id is string", StringComparison.Ordinal));
        Assert.Contains(lines, static found => IsAt(found, "RZR011", "Routed.razor", 1) && found.Contains("NOT_A_PARAMETER", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RazorValidate_OverASecuredComponentWithoutARoute_SaysTheAttributeDoesNothing() =>
        Assert.Contains(await LinesAsync("Secured.razor"), static found => IsAt(found, "RZR019", "Secured.razor", 1) && found.Contains("[Authorize] on Secured has no effect", StringComparison.Ordinal));

    [Fact]
    public async Task RazorValidate_OverTemplatesOfAComponent_ReportsOnlyTheUnknownTagAndTheRouterWithoutFound() =>
        Assert.Collection(
            (await LinesAsync("Guarded.razor")).Where(static line => line.StartsWith("RZR", StringComparison.Ordinal)),
            static found => Assert.True(IsAt(found, "RZR001", "Guarded.razor", 11) && found.Contains("Unlisted  UNKNOWN_COMPONENT", StringComparison.Ordinal), found),
            static found => Assert.True(IsAt(found, "RZR003", "Guarded.razor", 13) && found.Contains("Router.Found  MISSING_REQUIRED", StringComparison.Ordinal), found));

    [Fact]
    public async Task RazorValidate_OverTwoApplicationsWithOneRoute_ReportsOnlyTheClashInsideOne()
    {
        var text = await server.CallAsync("razor_validate", new() { ["scope"] = "solution", ["rules"] = "RZR006" });
        var found = Assert.Single(text.Replace('\\', '/').Split('\n'), static line => line.StartsWith("RZR", StringComparison.Ordinal));

        Assert.True(IsAt(found, "RZR006", "Legacy.razor", 1), found);
        Assert.Contains("/order/{Id:int}  DUPLICATE_ROUTE  also declared by src/Fixture.Blazor/Components/Detail.razor", found, StringComparison.Ordinal);
    }

    private async Task<string[]> LinesAsync(string file) =>
        (await server.CallAsync("razor_validate", new() { ["path"] = "src/Fixture.Blazor/Components/" + file })).Replace('\\', '/').Split('\n');

    private static bool IsAt(string found, string code, string file, int line) =>
        found.StartsWith(string.Create(CultureInfo.InvariantCulture, $"{code}  src/Fixture.Blazor/Components/{file}:{line}  "), StringComparison.Ordinal);
}
