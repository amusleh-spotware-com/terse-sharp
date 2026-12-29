using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class WebSecurityRuleTests
{
    private const string Local = "use LocalRedirect, which refuses an address of another site, or test Url.IsLocalUrl(";

    private const string LeadingSlash = "redirect only when it starts with one / and the next character is neither / nor a backslash";

    private const string Confine = ", or take Path.GetFullPath of the result and refuse it unless it starts with the folder and a separator";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.WebSecurity) { Others = [WebStubs.Types] };

    [Theory]
    [InlineData("public IActionResult Run(string returnUrl) => Redirect(returnUrl);", "returnUrl", Local + "returnUrl) first")]
    [InlineData("public IActionResult Run(string? returnUrl) => Redirect(returnUrl ?? \"/\");", "returnUrl", Local + "returnUrl) first")]
    [InlineData("public IActionResult Run(string? returnUrl) => Redirect(string.IsNullOrEmpty(returnUrl) ? \"/\" : returnUrl);", "returnUrl", Local + "returnUrl) first")]
    [InlineData("public IActionResult Run(LoginModel model) => Redirect(model.ReturnUrl);", "model.ReturnUrl", Local + "model.ReturnUrl) first")]
    [InlineData("public IActionResult Run() { string? next = Request.Query[\"next\"]; return Redirect(next!); }", "Request.Query[\"next\"]", Local + "Request.Query[\"next\"]) first")]
    [InlineData("public sealed class Login : PageModel { public IActionResult OnGet(string returnUrl) => Redirect(returnUrl); }", "returnUrl", Local + "returnUrl) first")]
    [InlineData("void Map(WebApplication app) => app.MapGet(\"/go\", (string url) => Results.Redirect(url));", "url", "use Results.LocalRedirect, which refuses an address of another site")]
    [InlineData("public void Run(string url) => Response.Redirect(url);", "url", LeadingSlash)]
    [InlineData("[SupplyParameterFromQuery] public string? Next { get; set; } void Go(NavigationManager pages) => pages.NavigateTo(Next!);", "Next", "navigate to it only when Uri.IsWellFormedUriString(Next, UriKind.Relative) is true, else to NavigationManager.ToBaseRelativePath of it")]
    public void Findings_ForARedirectTheRequestChose_NameIt(string member, string input, string fix) =>
        AssertFound(member, "redirects to " + input + ", which the request chose, so a link can send the user to another site", fix);

    [Fact]
    public void Findings_WhereTheFrameworkTestsLocalAddresses_OfferItsTest()
    {
        var probe = Probe with { Others = [WebStubs.Types, WebStubs.LocalTest] };

        Assert.Equal(["test RedirectHttpResult.IsLocalUrl(url) first"], probe.Findings(WebStubs.Controller("public void Run(string url) => Response.Redirect(url);")).Select(static finding => finding.Fix));
    }

    [Theory]
    [InlineData("public IActionResult Run(string returnUrl) { if (Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl); return Ok(); }")]
    [InlineData("public IActionResult Run(string returnUrl) => LocalRedirect(returnUrl);")]
    [InlineData("public IActionResult Run(string id) => Redirect(\"/orders/\" + id);")]
    [InlineData("public IActionResult Run(string id) => Redirect($\"/orders?id={id}\");")]
    [InlineData("public IActionResult Run(Guid id) => Redirect(id.ToString());")]
    [InlineData("public IActionResult Run(string url) => Redirect(url is \"/a\" or \"/b\" ? url : \"/\");")]
    [InlineData("public IActionResult Run(string url) { if (!Knows(url)) return Ok(); return Redirect(url); } bool Knows(string url) => url.Length > 3;")]
    [InlineData("public IActionResult Run([RegularExpression(\"^/[a-z]+$\")] string url) => Redirect(url);")]
    [InlineData("public IActionResult Run([FromServices] LoginModel settings) => Redirect(settings.ReturnUrl);")]
    [InlineData("[NonAction] public IActionResult Go(string url) => Redirect(url);")]
    [InlineData("private IActionResult Go(string url) => Redirect(url);")]
    public void Findings_ForARedirectThatStaysInside_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public string Run(IFormFile file) => Path.Combine(\"uploads\", file.FileName);")]
    [InlineData("public string Run(IFormFile file) { var name = Guid.NewGuid() + \"_\" + file.FileName; return Path.Combine(\"uploads\", name); }")]
    [InlineData("public async Task Run(IFormFile file) { var path = Path.Combine(\"uploads\", file.FileName); await using var target = File.Create(path); await file.CopyToAsync(target); }")]
    [InlineData("public async Task Run(IFormFile file) { await using var target = File.Create(\"uploads/\" + file.FileName); await file.CopyToAsync(target); }")]
    [InlineData("public string Run(IFormFile file) => Path.GetExtension(file.FileName) is \".png\" ? Path.Combine(\"uploads\", file.FileName) : \"\";")]
    public void Findings_ForAnUploadNameInAPath_OfferASafeName(string member) => AssertFound(
        member,
        "puts file.FileName, which the caller chose, into a path, so .. can leave the folder",
        "use Path.GetRandomFileName(), or Path.GetFileName(file.FileName) if the name must stay");

    [Theory]
    [InlineData("public string Run(string name) => File.ReadAllText(Path.Combine(\"files\", name));", "name")]
    [InlineData("public void Run(string name) { using var file = new FileStream($\"files/{name}.txt\", FileMode.Open); }", "name")]
    [InlineData("public IActionResult Run(string name) => PhysicalFile(\"/data/\" + name, \"text/plain\");", "name")]
    [InlineData("void Map(WebApplication app) => app.MapGet(\"/f\", (string name) => Results.File(\"/data/\" + name));", "name")]
    public void Findings_ForAPathTheRequestChose_NameThePart(string member, string input) => AssertFound(
        member,
        "opens a path made from " + input + ", which the request chose, so .. can leave the folder",
        "use Path.GetFileName(" + input + ")" + Confine);

    [Theory]
    [InlineData("public string Run(string name) => File.ReadAllText(name);", "name")]
    [InlineData("public void Run(LoginModel model) { var file = Path.Combine(model.ReturnUrl, Guid.NewGuid().ToString()); File.WriteAllText(file, string.Empty); }", "model.ReturnUrl")]
    public void Findings_ForAPathThatIsAllRequest_AskForAnAllowedFolder(string member, string input) => AssertFound(
        member,
        "opens the path in " + input + ", which the request chose, so it can name any file of the server",
        "refuse it unless Path.GetFullPath(" + input + ") starts with an allowed folder and a separator");

    [Theory]
    [InlineData("public string Run(IFormFile file) => Path.Combine(\"uploads\", Path.GetFileName(file.FileName));")]
    [InlineData("public string Run(IFormFile file) => Path.Combine(\"uploads\", Path.GetRandomFileName() + Path.GetExtension(file.FileName));")]
    [InlineData("public string Run(string name) => File.ReadAllText(Path.Combine(\"files\", Path.GetFileName(name)));")]
    [InlineData("public string Run(string name) { var full = Path.GetFullPath(Path.Combine(\"files\", name)); return full.StartsWith(\"/files/\", StringComparison.Ordinal) ? File.ReadAllText(full) : \"\"; }")]
    [InlineData("public string Run(Guid id) => File.ReadAllText($\"files/{id}.txt\");")]
    [InlineData("public void Run(string body) => File.WriteAllText(\"note.txt\", body);")]
    [InlineData("public bool Run(string name) => File.Exists(name);")]
    [InlineData("private string Load(string name) => File.ReadAllText(name);")]
    public void Findings_ForAPathThatStaysInside_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public Task<string> Run(string url) => client.GetStringAsync(url);", "url", "new Uri(url).Host")]
    [InlineData("public Task<string> Run(Uri target) => client.GetStringAsync(target);", "target", "target.Host")]
    [InlineData("public Task<int> Run(string url) => client.GetFromJsonAsync<int>(url);", "url", "new Uri(url).Host")]
    [InlineData("public HttpRequestMessage Run(string url) => new HttpRequestMessage(HttpMethod.Get, new Uri(url));", "url", "new Uri(url).Host")]
    public void Findings_ForAnAddressTheCallerChose_AskForAHostList(string member, string input, string host) => AssertFound(
        member,
        "requests the address in " + input + ", which the caller chose, so it can reach internal services",
        "compare " + host + " with a list of known hosts before the call");

    [Theory]
    [InlineData("public Task<string> Run(string id) => client.GetStringAsync(\"https://shop.test/orders/\" + id);")]
    [InlineData("public Task<string> Run(string url) { var address = new Uri(url); if (address.Host != \"shop.test\") throw new ArgumentException(url); return client.GetStringAsync(address); }")]
    [InlineData("public Task<string> Run(string url, HashSet<string> hosts) => hosts.Contains(new Uri(url).Host) ? client.GetStringAsync(url) : Task.FromResult(\"\");")]
    [InlineData("Task<string> Load(string url) => client.GetStringAsync(url);")]
    public void Findings_ForAnAddressTheServerChose_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("[Authorize, AllowAnonymous] public IActionResult Run() => Ok();", "Run")]
    [InlineData("[Authorize] [AllowAnonymousAttribute] public sealed class Inner : ControllerBase { }", "Inner")]
    public void Findings_ForAuthorizeAndAllowAnonymousTogether_SayWhichWins(string member, string target) =>
        AssertFound(member, "AllowAnonymous switches Authorize off on " + target, "remove [AllowAnonymous], or remove [Authorize] if everyone may call it");

    [Fact]
    public void Findings_ForAnOpenActionInAClosedController_AreNone() =>
        AssertSilent("[Authorize] public sealed class Inner : ControllerBase { [AllowAnonymous] public IActionResult Run() => Ok(); }");

    [Theory]
    [InlineData("public void Run(Order order) { db.Orders.Add(order); db.SaveChanges(); }")]
    [InlineData("public async Task Run(Order order) { db.Update(order); await db.SaveChangesAsync(); }")]
    [InlineData("void Map(WebApplication app) => app.MapPost(\"/o\", (Order order) => { db.Orders.Add(order); return db.SaveChanges(); });")]
    public void Findings_ForAnEntitySavedAsSent_AskForARequestType(string member) => AssertFound(
        member,
        "saves order as the request sent it, so the caller sets every column",
        "take a request type with only the fields a caller may set, and copy them into a new Order");

    [Theory]
    [InlineData("public void Run(Order order) { order.OwnerId = 1; db.Orders.Add(order); db.SaveChanges(); }")]
    [InlineData("public void Run([Bind(\"Name\")] Order order) { db.Orders.Add(order); db.SaveChanges(); }")]
    [InlineData("public void Run(string name) { db.Orders.Add(new Order { Name = name }); db.SaveChanges(); }")]
    [InlineData("private void Save(Order order) { db.Orders.Add(order); db.SaveChanges(); }")]
    [InlineData("public void Run(Order order) { var orders = new List<Order>(); orders.Add(order); db.SaveChanges(); }")]
    public void Findings_ForAnEntityTheServerFills_AreNone(string member) => AssertSilent(member);

    [Fact]
    public void Findings_AtReject_KeepTheAdvisoryShapesAtWarn()
    {
        var probe = Probe with { Policy = """{"policy":{"rules":{"webSecurity":"reject"}}}""" };

        Assert.Equal([PolicyAction.Warn], probe.Findings(WebStubs.Controller("public Task<string> Run(string url) => client.GetStringAsync(url);")).Select(static finding => finding.Action));
        Assert.Equal([PolicyAction.Reject], probe.Findings(WebStubs.Controller("public IActionResult Run(string url) => Redirect(url);")).Select(static finding => finding.Action));
    }

    [Fact]
    public void Judge_InATestProject_LeavesTheShapesAlone()
    {
        using var workspace = new AdhocWorkspace();

        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var open = CSharpSyntaxTree.ParseText("[AllowAnonymous, Authorize] class C { }", cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<AttributeSyntax>().First();
        var rule = WebSecurityRule.Rules.Single(static candidate => candidate.Kinds is [SyntaxKind.Attribute]);
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);

        Assert.Single(rule.Judge(open, context));
        Assert.Empty(rule.Judge(open, context with { Project = tests }));
    }

    private static void AssertFound(string member, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(WebStubs.Controller(member)));
        Assert.Equal([(measured, fix)], Probe.Findings(WebStubs.Controller(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(WebStubs.Controller(member)));
        Assert.Empty(Probe.Measured(WebStubs.Controller(member)));
    }
}
