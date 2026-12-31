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

    internal const string Picker = """
        @using System.Collections.Generic
        @typeparam TItem
        @if (Value is not null)
        {
            var same = EqualityComparer<TItem>.Default.Equals(Value, Value);
            <p>@same</p>
        }
        @code {
            [Parameter]
            public TItem? Value { get; set; }
        }
        """;

    internal const string Columns = """
        @typeparam TKey
        @typeparam TRow
        @typeparam TCell
        <p>@ChildContent?.Invoke("a")</p>
        @code {
            [Parameter]
            public RenderFragment<string>? ChildContent { get; set; }
        }
        """;

    internal const string Tabled = """
        @using Microsoft.AspNetCore.Components.Authorization
        <AuthorizeView Context="auth">@auth.User.Identity?.Name</AuthorizeView>
        <Columns TKey="int" TRow="long" TCell="bool" Context="row">@row.Length</Columns>
        <Columns TKey="int" TRow="long" TCell="bool" Bogus="1" />
        <Badge Kind="a" Context="none" />
        """;

    internal const string Nested = """
        <Badge Kind="outer">
            <Badge Kind=@(1 > 0 ? "a" : "b") />
        </Badge>
        <p>after</p>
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
    public async Task RazorValidate_OverAGenericComponentAndItsUse_ReportsOnlyTheAttributeNothingDeclares()
    {
        var declared = await LinesAsync("Picker.razor");
        var used = await LinesAsync("Picked.razor");
        var found = Assert.Single(used, static line => line.StartsWith("RZR", StringComparison.Ordinal));

        Assert.DoesNotContain(declared, static line => line.StartsWith("RZR", StringComparison.Ordinal));
        Assert.True(IsAt(found, "RZR002", "Picked.razor", 1) && found.Contains("Picker.Bogus  UNKNOWN_PARAMETER", StringComparison.Ordinal), found);
    }

    [Fact]
    public async Task RazorValidate_OverContextOnAComponentAndThreeTypeParameters_ReportsOnlyWhatNothingDeclares() =>
        Assert.Collection(
            (await LinesAsync("Tabled.razor")).Where(static line => line.StartsWith("RZR", StringComparison.Ordinal)),
            static found => Assert.True(IsAt(found, "RZR002", "Tabled.razor", 4) && found.Contains("Columns.Bogus  UNKNOWN_PARAMETER", StringComparison.Ordinal), found),
            static found => Assert.True(IsAt(found, "RZR002", "Tabled.razor", 5) && found.Contains("Badge.Context  UNKNOWN_PARAMETER", StringComparison.Ordinal), found));

    [Fact]
    public async Task RazorRemoveElement_AroundASelfClosedCopyWithAnUnquotedValue_TakesOutTheWholeElement()
    {
        var preview = await server.CallAsync("razor_remove_element", new() { ["path"] = "src/Fixture.Blazor/Components/Nested.razor", ["target"] = "Badge", ["dryRun"] = true });
        var removed = preview.Split('\n').Select(static line => line.TrimEnd()).Where(static line => line.StartsWith('-') && !line.StartsWith("---", StringComparison.Ordinal));

        Assert.Equal(["-<Badge Kind=\"outer\">", "-    <Badge Kind=@(1 > 0 ? \"a\" : \"b\") />", "-</Badge>"], removed);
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

    [Fact]
    public async Task EditText_RenamingAMemberAndItsUseInMarkup_IsGatedOnTheMarkupOfTheBatchAndKeepsIt()
    {
        var renamed = await RenamedAsync("Symbol", "Ticker", "Ticker");
        var later = await server.CallAsync("edit_text", new() { ["path"] = Order, ["oldText"] = "string Ticker", ["newText"] = "string Broken", ["dryRun"] = true });
        var restored = await RenamedAsync("Ticker", "Symbol", "Symbol");

        Assert.Contains("Order.cs  changedLines=1", renamed, StringComparison.Ordinal);
        Assert.Contains("Dashboard.razor  changedLines=1  edits=1/1", renamed, StringComparison.Ordinal);
        Assert.Contains("does not contain a definition for 'Ticker'", later, StringComparison.Ordinal);
        Assert.Contains("Order.cs  changedLines=1", restored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WhoseMarkupUsesAMemberNothingDeclares_RollsBackBothFiles()
    {
        var refused = await RenamedAsync("Symbol", "Ticker", "Missing");
        var kept = await server.CallAsync("search_text", new() { ["queries"] = new[] { "@row.Symbol", "string Symbol" }, ["paths"] = new[] { Order, Dashboard } });

        Assert.StartsWith("ERROR CompileRegression", refused, StringComparison.Ordinal);
        Assert.Contains("does not contain a definition for 'Missing'", refused, StringComparison.Ordinal);
        Assert.StartsWith("2 matches", kept, StringComparison.Ordinal);
    }

    private const string Order = "src/Fixture.Blazor/Models/Order.cs";
    private const string Dashboard = "src/Fixture.Blazor/Components/Dashboard.razor";

    [Theory]
    [InlineData("edit_text")]
    [InlineData("write_text")]
    public async Task ABatchWithAReadOnlyMarkupFile_IsRefusedAndLeavesBothFilesAsTheyWere(string tool)
    {
        var before = await BothAsync();
        var refused = string.Empty;

        File.SetAttributes(server.PathOf(Dashboard), FileAttributes.ReadOnly);

        try
        {
            refused = tool is "edit_text" ? await RenamedAsync("Symbol", "Ticker", "Ticker") : await RewrittenAsync();
        }
        finally
        {
            File.SetAttributes(server.PathOf(Dashboard), FileAttributes.Normal);
        }

        Assert.StartsWith("ERROR ReadOnly", refused, StringComparison.Ordinal);
        Assert.Equal(before, await BothAsync());
    }

    [Fact]
    public async Task ABatchWhoseSecondCSharpFileIsReadOnly_IsRefusedAndLeavesEveryFileAsItWas()
    {
        const string Service = "src/Fixture.Blazor/Services/IOrderService.cs";
        var before = await BothAsync();
        var refused = string.Empty;

        File.SetAttributes(server.PathOf(Service), FileAttributes.ReadOnly);

        try
        {
            refused = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["path"] = Order, ["oldText"] = "string Symbol", ["newText"] = "string Ticker" },
                    new Dictionary<string, object?> { ["path"] = Service, ["oldText"] = "public interface", ["newText"] = "public partial interface" },
                    new Dictionary<string, object?> { ["path"] = Dashboard, ["oldText"] = "@row.Symbol", ["newText"] = "@row.Ticker" },
                },
            });
        }
        finally
        {
            File.SetAttributes(server.PathOf(Service), FileAttributes.Normal);
        }

        Assert.StartsWith("ERROR ReadOnly", refused, StringComparison.Ordinal);
        Assert.Contains("IOrderService.cs", refused, StringComparison.Ordinal);
        Assert.Equal(before, await BothAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABatchWithACSharpFileAnotherProgramHolds_IsRefusedAndLeavesEveryFileAsItWas(bool isAlone)
    {
        const string Service = "src/Fixture.Blazor/Services/IOrderService.cs";

        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows refuses to write a file another program holds open");

        var before = await BothAsync();
        var service = new Dictionary<string, object?> { ["path"] = Service, ["oldText"] = "public interface", ["newText"] = "public partial interface" };
        var order = new Dictionary<string, object?> { ["path"] = Order, ["oldText"] = "public sealed record", ["newText"] = "public sealed partial record" };
        var refused = string.Empty;

        await using (new FileStream(server.PathOf(Service), FileMode.Open, FileAccess.Read, FileShare.Read))
            refused = await server.CallAsync("edit_text", new() { ["edits"] = isAlone ? new object[] { service } : [order, service] });

        Assert.StartsWith("ERROR FileLocked", refused, StringComparison.Ordinal);
        Assert.Contains("IOrderService.cs", refused, StringComparison.Ordinal);
        Assert.Equal(before, await BothAsync());
        Assert.DoesNotContain("partial", await server.CallAsync("get_symbol", new() { ["symbolId"] = "IOrderService" }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_RewritingAMemberAndItsUseInMarkup_LandsBothAndUndoRevertsBoth()
    {
        var before = await BothAsync();
        var landed = await RewrittenAsync();
        var after = await BothAsync();
        var undone = await server.CallAsync("undo_last_change", []);
        var errors = await server.CallAsync("get_diagnostics", new() { ["severity"] = "error" });

        Assert.DoesNotContain("ERROR ", landed, StringComparison.Ordinal);
        Assert.All(before.Zip(after), static pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.Contains("reverted the last change", undone, StringComparison.Ordinal);
        Assert.Equal(before, await BothAsync());
        Assert.DoesNotContain("CS1061", errors, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR ", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UndoLastChange_WhenTheMarkupOfTheBatchWasSavedSince_RefusesAndKeepsBothFiles()
    {
        var before = await BothAsync();

        await RenamedAsync("Symbol", "Ticker", "Ticker");
        await File.AppendAllTextAsync(server.PathOf(Dashboard), "<p>saved outside</p>\n", TestContext.Current.CancellationToken);

        var saved = await BothAsync();
        var refused = await server.CallAsync("undo_last_change", []);
        var kept = await BothAsync();

        await RenamedAsync("Ticker", "Symbol", "Symbol");
        await File.WriteAllBytesAsync(server.PathOf(Dashboard), before[1], TestContext.Current.CancellationToken);

        Assert.Contains("nothing to undo - ", refused, StringComparison.Ordinal);
        Assert.Contains("Dashboard.razor", refused, StringComparison.Ordinal);
        Assert.Equal(saved, kept);
    }

    [Fact]
    public async Task WriteText_CreatingAComponentAndTheCodeThatNamesIt_IsGatedOnBothAndTheNextEditSeesIt()
    {
        const string Services = "src/Fixture.Blazor/Services/Newborns.cs";
        object[] files =
        [
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Blazor/Components/Newborn.razor", ["content"] = "<p>@Weight</p>\n\n@code {\n    [Parameter]\n    public int Weight { get; set; }\n}\n" },
            new Dictionary<string, object?> { ["path"] = Services, ["content"] = Naming("Newborn") },
        ];

        var landed = await server.CallAsync("write_text", new() { ["files"] = files });
        var known = await server.CallAsync("edit_text", new() { ["path"] = Services, ["oldText"] = "Components.Newborn", ["newText"] = "Components.Newborn.Weight", ["dryRun"] = true });
        var unknown = await server.CallAsync("edit_text", new() { ["path"] = Services, ["oldText"] = "Components.Newborn", ["newText"] = "Components.Newborn.Height", ["dryRun"] = true });

        Assert.DoesNotContain("ERROR ", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("UNRESOLVED", landed, StringComparison.Ordinal);
        Assert.True(File.Exists(server.PathOf("src/Fixture.Blazor/Components/Newborn.razor")));
        Assert.Contains("errors=0 (+0)", known, StringComparison.Ordinal);
        Assert.Contains("does not contain a definition for 'Height'", unknown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Fixture.Blazor")]
    [InlineData("Fixture.Admin")]
    public async Task WriteText_CreatingAComponentWithAnError_RollsTheBatchBack_WhicheverProjectTheCodeIsIn(string project)
    {
        const string Page = "src/Fixture.Blazor/Components/Flawed.razor";
        var code = $"src/{project}/Plain.cs";
        object[] files =
        [
            new Dictionary<string, object?> { ["path"] = Page, ["content"] = "<p>@Weight</p>\n\n@code {\n    public int Weight { get; set; } = \"heavy\";\n}\n" },
            new Dictionary<string, object?> { ["path"] = code, ["content"] = "namespace Fixture.Plainly;\n\npublic static class Plain;\n" },
        ];

        var answer = await server.CallAsync("write_text", new() { ["files"] = files });

        Assert.StartsWith("ERROR CompileRegression", answer, StringComparison.Ordinal);
        Assert.Contains("CS0029", answer, StringComparison.Ordinal);
        Assert.False(File.Exists(server.PathOf(Page)));
        Assert.False(File.Exists(server.PathOf(code)));
    }

    [Fact]
    public async Task UndoLastChange_AfterAPageWasDeleted_BringsItBackAcrossTheReload()
    {
        const string Page = "src/Fixture.Blazor/Components/Erased.razor";

        await server.CallAsync("write_text", new() { ["path"] = Page, ["content"] = "<p>erased</p>\n" });

        var written = await File.ReadAllBytesAsync(server.PathOf(Page), TestContext.Current.CancellationToken);

        Assert.Contains("deleted", await server.CallAsync("write_text", new() { ["path"] = Page, ["delete"] = true }), StringComparison.Ordinal);
        await server.CallAsync("get_diagnostics", new() { ["minSeverity"] = "error" });
        Assert.Contains("restored  ", await server.CallAsync("undo_last_change", []), StringComparison.Ordinal);
        Assert.Equal(written, await File.ReadAllBytesAsync(server.PathOf(Page), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WriteText_NamingAComponentAnotherProgramWrote_ResolvesItWithoutAReload()
    {
        const string Stray = "src/Fixture.Blazor/Components/Stray.razor";

        await File.WriteAllTextAsync(server.PathOf(Stray), "<p>stray</p>\n", TestContext.Current.CancellationToken);
        await server.CallAsync("razor_outline", new() { ["path"] = Stray });

        var previewed = await server.CallAsync("write_text", new() { ["path"] = "src/Fixture.Blazor/Services/Strays.cs", ["content"] = Naming("Stray"), ["dryRun"] = true });

        Assert.Contains("errors=0 (+0)", previewed, StringComparison.Ordinal);
        Assert.DoesNotContain("UNRESOLVED", previewed, StringComparison.Ordinal);
    }

    private static string Naming(string component) =>
        $"namespace Fixture.Blazor.Services;\n\npublic static class {component}s\n{{\n    public static string Name {{ get; }} = nameof(Fixture.Blazor.Components.{component});\n}}\n";

    private async Task<byte[][]> BothAsync() =>
    [
        await File.ReadAllBytesAsync(server.PathOf(Order), TestContext.Current.CancellationToken),
        await File.ReadAllBytesAsync(server.PathOf(Dashboard), TestContext.Current.CancellationToken),
    ];

    private async Task<string> RewrittenAsync()
    {
        object[] files = [await FileAsync(Order, "string Symbol", "string Ticker"), await FileAsync(Dashboard, "@row.Symbol", "@row.Ticker")];

        return await server.CallAsync("write_text", new() { ["files"] = files });
    }

    private async Task<Dictionary<string, object?>> FileAsync(string path, string from, string to) => new()
    {
        ["path"] = path,
        ["content"] = (await File.ReadAllTextAsync(server.PathOf(path), TestContext.Current.CancellationToken)).Replace(from, to, StringComparison.Ordinal),
    };

    private Task<string> RenamedAsync(string from, string to, string used) => server.CallAsync("edit_text", new()
    {
        ["edits"] = new object[]
        {
            new Dictionary<string, object?> { ["path"] = Order, ["oldText"] = "string " + from, ["newText"] = "string " + to },
            new Dictionary<string, object?> { ["path"] = Dashboard, ["oldText"] = "@row." + from, ["newText"] = "@row." + used },
        },
    });

    private async Task<string[]> LinesAsync(string file) =>
        (await server.CallAsync("razor_validate", new() { ["path"] = "src/Fixture.Blazor/Components/" + file })).Replace('\\', '/').Split('\n');

    private static bool IsAt(string found, string code, string file, int line) =>
        found.StartsWith(string.Create(CultureInfo.InvariantCulture, $"{code}  src/Fixture.Blazor/Components/{file}:{line}  "), StringComparison.Ordinal);
}
