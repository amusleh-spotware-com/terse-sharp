using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class BlazorRuleTests
{
    private const string InBackground = "Task Load() => Task.Run(() => { StateHasChanged(); });";

    private const string Open = "[Parameter] public bool Open { get; set; } void Toggle() => Open = !Open; ";

    private const string Script = "[Inject] IJSRuntime Script { get; set; } = null!; ";

    private const string Navigation = "[Inject] NavigationManager Navigation { get; set; } = null!; ";

    private const string Tree = "protected override void BuildRenderTree(RenderTreeBuilder builder)";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.Blazor) { Others = [BlazorStubs.Usings, BlazorStubs.Types] };

    [Theory]
    [InlineData("System.Threading.Timer Start() => new(_ => StateHasChanged(), null, 0, 1);", "a System.Threading.Timer callback")]
    [InlineData(InBackground, "Task.Run")]
    [InlineData("Task Load() => Task.Run(this.StateHasChanged);", "Task.Run")]
    [InlineData("void Start() => Task.Run(() => Refresh()); void Refresh() => StateHasChanged();", "Task.Run")]
    [InlineData("void Start(System.Timers.Timer timer) => timer.Elapsed += OnTick; void OnTick(object? sender, System.Timers.ElapsedEventArgs e) => StateHasChanged();", "timer.Elapsed")]
    [InlineData("IDisposable Start(HubConnection hub) => hub.On<string>(\"price\", _ => StateHasChanged());", "hub.On<string>")]
    public void Findings_ForARenderAskedForInTheBackground_NameTheCaller(string members, string starter) =>
        AssertFound(Card(members), "calls StateHasChanged from " + starter + ", off the renderer's thread", "InvokeAsync(StateHasChanged)");

    [Theory]
    [InlineData("System.Threading.Timer Start() => new(_ => InvokeAsync(StateHasChanged), null, 0, 1);")]
    [InlineData("Task Load() => Task.Run(() => InvokeAsync(() => StateHasChanged()));")]
    [InlineData("void Save() => StateHasChanged();")]
    [InlineData("void Save(List<int> items) => items.ForEach(_ => StateHasChanged());")]
    [InlineData("void Start() => Task.Run(Refresh); void Refresh() { if (CheckAccess()) StateHasChanged(); } static bool CheckAccess() => true;")]
    [InlineData("Task Load(Task before) => before.ContinueWith(_ => StateHasChanged(), TaskScheduler.FromCurrentSynchronizationContext());")]
    public void Findings_ForARenderOnTheRenderersThread_AreEmpty(string members) => AssertSilent(Card(members));

    [Theory]
    [InlineData("protected override void OnAfterRender(bool firstRender) => StateHasChanged();", "firstRender")]
    [InlineData("protected override async Task OnAfterRenderAsync(bool first) { await InvokeAsync(StateHasChanged); }", "first")]
    public void Findings_ForARenderAfterEveryRender_NameTheGuard(string members, string first) =>
        AssertFound(Card(members), "calls StateHasChanged after every render, so the component renders forever", "guard it: if (" + first + ") StateHasChanged()");

    [Theory]
    [InlineData("protected override void OnAfterRender(bool firstRender) { if (firstRender) StateHasChanged(); }")]
    [InlineData("protected override void OnAfterRender(bool firstRender) { if (!firstRender) return; StateHasChanged(); }")]
    [InlineData("protected override async Task OnAfterRenderAsync(bool firstRender) { await Task.Delay(100); StateHasChanged(); }")]
    [InlineData("protected override bool ShouldRender() => false; protected override void OnAfterRender(bool firstRender) => StateHasChanged();")]
    public void Findings_ForAGuardedRenderAfterARender_AreEmpty(string members) => AssertSilent(Card(members));

    [Theory]
    [InlineData("public void Dispose() { }", "Card.Dispose is never called, Card does not implement IDisposable", "add IDisposable to Card, in a .razor file with @implements IDisposable")]
    [InlineData("public ValueTask DisposeAsync() => default;", "Card.DisposeAsync is never called, Card does not implement IAsyncDisposable", "add IAsyncDisposable to Card, in a .razor file with @implements IAsyncDisposable")]
    [InlineData("[PersistentState] internal int Count { get; set; }", "[PersistentState] on Count, which is not public, throws when the component is created", "make Count public")]
    [InlineData(Tree + " => builder.SetKey(Guid.NewGuid());", "the key Guid.NewGuid() is new on every render, so the element is rebuilt and loses its state", "use the item's own id as the key, or no key")]
    [InlineData(Tree + " => builder.SetKey(new List<int>());", "the key new List<int>() is new on every render, so the element is rebuilt and loses its state", "use the item's own id as the key, or no key")]
    [InlineData("[Parameter] public Action<int>? OnSaved { get; set; }", "the parameter OnSaved is a plain delegate, so the parent does not render again when it runs", "public EventCallback<int> OnSaved { get; set; }")]
    [InlineData("[Parameter] public Func<Task>? SavedCallback { get; set; }", "the parameter SavedCallback is a plain delegate, so the parent does not render again when it runs", "public EventCallback SavedCallback { get; set; }")]
    [InlineData("[Inject] public Shop Database { get; set; } = null!;", "injects Shop, which lives as long as the circuit and is shared by overlapping events", "inject IDbContextFactory<Shop> and create one context per operation")]
    public void Findings_ForAMemberTheFrameworkMisreads_NameTheRightForm(string members, string measured, string fix) => AssertFound(Card(members), measured, fix);

    [Theory]
    [InlineData("private void Dispose() { }")]
    [InlineData("public void Dispose(bool all) { }")]
    [InlineData("[PersistentState] public int Count { get; set; }")]
    [InlineData(Tree + " => builder.SetKey(new { Id = 1 });")]
    [InlineData(Tree + " => builder.SetKey(new Key(1));")]
    [InlineData("void Show(RenderTreeBuilder builder, object item) => builder.SetKey(item);")]
    [InlineData("[Parameter] public Action<int>? Configure { get; set; }")]
    [InlineData("[Parameter] public Func<int, Task<int>>? OnLoad { get; set; }")]
    [InlineData("[Parameter] public EventCallback OnSaved { get; set; }")]
    [InlineData("public Action? OnSaved { get; set; }")]
    [InlineData("[Inject] public IDbContextFactory<Shop> Databases { get; set; } = null!;")]
    [InlineData("[Inject] public Shop Database { get; set; } = null!; [SupplyParameterFromForm] public string? Name { get; set; }")]
    [InlineData("[CascadingParameter] public HttpContext? Context { get; set; }")]
    public void Findings_ForAMemberTheFrameworkReads_AreEmpty(string members) => AssertSilent(Card(members));

    [Theory]
    [InlineData(Open, "Open")]
    [InlineData("[Parameter] public int Page { get; set; } void Next() => this.Page++;", "Page")]
    public void Findings_ForAComponentThatWritesItsParameter_NameIt(string members, string parameter) => AssertFound(
        Card(members),
        "writes its own parameter " + parameter + ", and the parent's next render puts the old value back",
        "keep the value in a private field, or raise " + parameter + "Changed so the parent stores it");

    [Theory]
    [InlineData(Open + "[Parameter] public EventCallback<bool> OpenChanged { get; set; }")]
    [InlineData("[Parameter] public string? Title { get; set; } protected override void OnParametersSet() => Title = Title ?? \"a\";")]
    [InlineData("[Parameter] public string? Title { get; set; } void Fill() => Title ??= \"a\";")]
    [InlineData("[Parameter] public string? Title { get; set; } protected override void OnParametersSet() => Normalize(); void Normalize() => Title = \"a\";")]
    [InlineData("[Parameter] public string? Title { get; set; } static Card Make() => new Card { Title = \"a\" };")]
    [InlineData("public bool Shown { get; set; } void Toggle() => Shown = !Shown;")]
    public void Findings_ForAWriteTheParentCannotUndo_AreEmpty(string members) => AssertSilent(Card(members));

    [Theory]
    [InlineData("protected override async Task OnInitializedAsync() { await Script.InvokeVoidAsync(\"a\"); }", "OnInitializedAsync")]
    [InlineData("protected override void OnParametersSet() => Script.InvokeVoidAsync(\"a\");", "OnParametersSet")]
    public void Findings_ForAScriptCalledBeforeTheFirstRender_NameTheMethod(string members, string method) => AssertFound(
        Card(Script + members),
        "calls JavaScript in " + method + ", which throws while the page is prerendered",
        "move it to OnAfterRenderAsync, under if (firstRender)");

    [Theory]
    [InlineData(Script + "protected override async Task OnAfterRenderAsync(bool firstRender) { await Script.InvokeVoidAsync(\"a\"); }")]
    [InlineData(Script + "protected override async Task OnInitializedAsync() { if (OperatingSystem.IsBrowser()) await Script.InvokeVoidAsync(\"a\"); }")]
    [InlineData(Script + "protected override async Task OnInitializedAsync() { try { await Script.InvokeVoidAsync(\"a\"); } catch (InvalidOperationException) { } }")]
    [InlineData("[Inject] IJSInProcessRuntime Script { get; set; } = null!; protected override void OnInitialized() => Script.InvokeVoidAsync(\"a\");")]
    [InlineData(Script + "static readonly object Mode = new InteractiveServerRenderMode(prerender: false); protected override void OnInitialized() => Script.InvokeVoidAsync(\"a\");")]
    public void Findings_ForAScriptCalledWhenTheBrowserIsThere_AreEmpty(string members) => AssertSilent(Card(members));

    [Theory]
    [InlineData("(MarkupString)text", "text")]
    [InlineData("new MarkupString(\"<b>\" + text)", "\"<b>\" + text")]
    public void Findings_ForMarkupFromAValue_NameTheValue(string shown, string value) => AssertFound(
        Card("MarkupString Show(string text) => " + shown + ";"),
        "MarkupString writes " + value + " to the page as HTML, script included",
        "render the text itself so it is encoded, or sanitize it first");

    [Theory]
    [InlineData("(MarkupString)\"<br>\"")]
    [InlineData("(MarkupString)(count > 1 ? \"<b>\" : \"</b>\")")]
    [InlineData("(MarkupString)$\"<b>{count}</b>\"")]
    [InlineData("(MarkupString)Sanitize(text)")]
    [InlineData("(MarkupString)words[\"a\"].Value")]
    [InlineData("(MarkupString)Rule")]
    public void Findings_ForMarkupNobodyElseWrites_AreEmpty(string shown) =>
        AssertSilent(Card("static readonly string Rule = \"<hr>\"; static string Sanitize(string text) => text; MarkupString Show(string text, int count, IStringLocalizer words) => " + shown + ";"));

    [Theory]
    [InlineData("var built = new StringBuilder(); built.Append(\"<b>\").Append(WebUtility.HtmlEncode(text)); built.Append($\"<i>{(WebUtility.HtmlEncode(text))}</i>\"); return new MarkupString(built.ToString());")]
    [InlineData("var encoded = WebUtility.HtmlEncode(text); var built = new StringBuilder(encoded); return new MarkupString(built.ToString());")]
    [InlineData("var encoded = WebUtility.HtmlEncode(text); return (MarkupString)(\"<b>\" + encoded);")]
    [InlineData("var html = \"<b>\"; html += \"</b>\"; return (MarkupString)html;")]
    public void Findings_ForMarkupBuiltFromEncodedPieces_AreEmpty(string body) => AssertSilent(Building(body));

    [Theory]
    [InlineData("var built = new StringBuilder(); built.Append(WebUtility.HtmlEncode(text)).Append(text); return new MarkupString(built.ToString());", "built.ToString()")]
    [InlineData("var built = new StringBuilder(\"a\"); Fill(built); return new MarkupString(built.ToString());", "built.ToString()")]
    [InlineData("var html = text; return (MarkupString)html;", "html")]
    [InlineData("var html = \"\"; html = html + text; return (MarkupString)html;", "html")]
    [InlineData("return (MarkupString)(WebUtility.HtmlEncode(text) + text);", "(WebUtility.HtmlEncode(text) + text)")]
    public void Findings_ForMarkupWithOneRawPiece_NameTheValue(string body, string value) => AssertFound(
        Building(body),
        "MarkupString writes " + value + " to the page as HTML, script included",
        "render the text itself so it is encoded, or sanitize it first");

    [Fact]
    public void Findings_ForAHandlerThatCapturesTheLoopCounter_NameTheCopy() => AssertFound(
        Card(Loop("for (var i = 0; i < 3; i++)", "", "i")),
        "the event handler captures the loop counter i, so every handler sees its last value",
        "copy it inside the loop, var current = i, and use current in the handler");

    [Theory]
    [InlineData("for (var i = 0; i < 3; i++)", "var current = i;", "current")]
    [InlineData("foreach (var i in new[] { 1, 2 })", "", "i")]
    public void Findings_ForAHandlerWithItsOwnCopy_AreEmpty(string loop, string copy, string used) => AssertSilent(Card(Loop(loop, copy, used)));

    [Theory]
    [InlineData("protected override void OnInitialized() { try { Navigation.NavigateTo(\"/\"); } catch (Exception) { } }")]
    [InlineData("[SupplyParameterFromForm] public string? Name { get; set; } void Save() { try { Navigation.NavigateTo(\"/\"); } catch { } }")]
    public void Findings_ForARedirectInsideACatchAll_OfferTheOrder(string members) => AssertFound(
        Card(Navigation + members),
        "the catch around NavigateTo swallows the NavigationException that carries the redirect in static rendering",
        "call NavigateTo after the try, or put catch (NavigationException) { throw; } first");

    [Theory]
    [InlineData("protected override void OnInitialized() { try { Navigation.NavigateTo(\"/\"); } catch (NavigationException) { throw; } catch (Exception) { } }")]
    [InlineData("protected override void OnInitialized() { try { Navigation.NavigateTo(\"/\"); } catch (Exception) { throw; } }")]
    [InlineData("protected override void OnInitialized() { try { Navigation.NavigateTo(\"/\"); } catch (Exception exception) when (exception is not NavigationException) { } }")]
    [InlineData("protected override void OnInitialized() { try { } catch (Exception) { } Navigation.NavigateTo(\"/\"); }")]
    [InlineData("void Save() { try { Navigation.NavigateTo(\"/\"); } catch (Exception) { } }")]
    public void Findings_ForARedirectThatGetsOut_AreEmpty(string members) => AssertSilent(Card(Navigation + members));

    [Theory]
    [InlineData("[Authorize] sealed class Card : ComponentBase { }", "[Authorize] on Card has no effect, the router checks it only on a component with a route", "wrap the content in <AuthorizeView>, or put the attribute on the page that shows Card")]
    [InlineData("[Interactive] sealed class Card : ComponentBase { [CascadingParameter] public HttpContext? Context { get; set; } }", "uses HttpContext in an interactive component, which has no HTTP request after the first render", "use it on a statically rendered page or an endpoint, and pass the value in as a parameter")]
    [InlineData("[Interactive] sealed class Card : ComponentBase { [Inject] public SignInManager<string> Users { get; set; } = null!; }", "uses SignInManager in an interactive component, which has no HTTP request after the first render", "use it on a statically rendered page or an endpoint, and pass the value in as a parameter")]
    public void Findings_ForAComponentMarkedWrong_NameTheClass(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("[Authorize, Route(\"/a\")] sealed class Card : ComponentBase { }")]
    [InlineData("[Authorize] class Secured : ComponentBase { }")]
    [InlineData("[Authorize] sealed class Controller { }")]
    [InlineData("sealed class Card : ComponentBase, IDisposable { public void Dispose() { } }")]
    [InlineData("[Route(\"/a\")] sealed class Card : ComponentBase { " + Open + "}")]
    [InlineData("sealed class Plain { void StateHasChanged() { } Task Load() => Task.Run(StateHasChanged); public void Dispose() { } " + Open + "}")]
    public void Findings_ForAClassTheRuleDoesNotCover_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData(InBackground, PolicyAction.Reject)]
    [InlineData(Open, PolicyAction.Warn)]
    public void Findings_UnderReject_RefuseOnlyTheCertainShapes(string members, PolicyAction action) =>
        Assert.Equal(action, Assert.Single(Rejecting().Findings(Card(members))).Action);

    [Fact]
    public void Findings_InABrowserProject_OnlyWarnAboutTheThread()
    {
        var probe = Rejecting() with { Others = [BlazorStubs.Usings, BlazorStubs.Types, BlazorStubs.Browser] };

        Assert.Equal(PolicyAction.Warn, Assert.Single(probe.Findings(Card(InBackground))).Action);
        Assert.Empty(probe.Findings(Card(Script + "protected override void OnInitialized() => Script.InvokeVoidAsync(\"a\");")));
    }

    private static CodeRuleProbe Rejecting() => Probe with { Policy = """{"policy":{"rules":{"blazor":"reject"}}}""" };

    private static string Building(string body) =>
        "using System.Net; using System.Text; " + Card("static void Fill(StringBuilder built) { } MarkupString Show(string text) { " + body + " }");

    private static string Card(string members) => "sealed partial class Card : ComponentBase { " + members + " }";

    private static string Loop(string loop, string copy, string used) =>
        Tree + " { " + loop + " { " + copy + " builder.AddAttribute(0, \"onclick\", EventCallback.Factory.Create<int>(this, () => Select(" + used + "))); } } void Select(int index) { }";

    private static void AssertFound(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Equal([(measured, fix)], Probe.Findings(source).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }
}
