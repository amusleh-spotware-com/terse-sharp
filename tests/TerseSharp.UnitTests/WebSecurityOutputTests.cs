using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class WebSecurityOutputTests
{
    private const string OnlyInDevelopment = ", with the IHostEnvironment of the application";

    private const string Encode = "HtmlEncoder.Default.Encode(name)";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.WebSecurity) { Others = [WebStubs.Types] };

    [Theory]
    [InlineData("void Map(WebApplication app) => app.MapGet(\"/\", (string name) => Results.Content(\"<p>\" + name + \"</p>\", \"text/html\"));", Encode)]
    [InlineData("public IActionResult Run(string name) => Content(name, \"text/html; charset=utf-8\");", Encode)]
    [InlineData("HtmlString Show(string name) => new HtmlString($\"<b>{name}</b>\");", Encode)]
    [InlineData("object Show(IHtmlHelper html, string name) => html.Raw(name);", "write name without Raw so it is encoded, or sanitize it first")]
    public void Findings_ForTextWrittenAsHtml_NameThePart(string member, string fix) =>
        AssertFound(member, "writes name into the page as HTML, script included", fix);

    [Theory]
    [InlineData("public IActionResult Run(string name) => Content(\"<p>\" + HtmlEncoder.Default.Encode(name) + \"</p>\", \"text/html\");")]
    [InlineData("public IActionResult Run(string name) { var safe = HtmlEncoder.Default.Encode(name); return Content($\"<p>{safe}</p>\", \"text/html\"); }")]
    [InlineData("public IActionResult Run(int count) => Content($\"<p>{count}</p>\", \"text/html\");")]
    [InlineData("public IActionResult Run(string name) => Content(\"Hello \" + name, \"text/plain\");")]
    [InlineData("public IActionResult Run() => Content(File.ReadAllText(\"index.html\"), \"text/html\");")]
    [InlineData("public IActionResult Run() => Content(Render(), \"text/html\"); string Render() => \"<p></p>\";")]
    [InlineData("HtmlString Show() => new HtmlString(\"<br>\");")]
    [InlineData("object Show(IHtmlHelper html, Order order) => html.Raw(JsonSerializer.Serialize(order));")]
    [InlineData("MarkupString Show(string name) => new MarkupString(name);")]
    public void Findings_ForHtmlThatIsSafeOrJudgedElsewhere_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public IActionResult Run() { try { return Ok(); } catch (Exception ex) { return StatusCode(500, ex.ToString()); } }")]
    [InlineData("public IActionResult Run() { try { return Ok(); } catch (Exception ex) { return Ok(new { error = ex.StackTrace }); } }")]
    [InlineData("public async Task Run() { try { } catch (Exception ex) { await Response.WriteAsync(\"failed: \" + ex.ToString()); } }")]
    [InlineData("IResult Answer(Exception ex) => Results.Problem(detail: ex.ToString());")]
    [InlineData("IActionResult Answer(Exception ex) { if (environment.IsDevelopment()) return Ok(); return StatusCode(500, ex.ToString()); }")]
    public void Findings_ForAStackTraceInAResponse_AskForTheLog(string member) =>
        AssertFound(member, "sends the stack trace of ex to the caller", "log ex and answer Problem() with no detail from it");

    [Theory]
    [InlineData("IActionResult Answer(Exception ex) => StatusCode(500, ex.Message);")]
    [InlineData("IActionResult Answer(Exception ex) => Ok(ex.GetType().ToString());")]
    [InlineData("IActionResult Answer(Exception ex) => StatusCode(500, environment.IsDevelopment() ? ex.ToString() : \"failed\");")]
    [InlineData("IActionResult Answer(Exception ex) { if (environment.IsDevelopment()) { return StatusCode(500, ex.ToString()); } return Ok(); }")]
    [InlineData("IActionResult Answer(Exception ex) { if (!environment.IsDevelopment()) return Ok(); return StatusCode(500, ex.ToString()); }")]
    [InlineData("IActionResult Answer(Exception ex) { if (environment.IsProduction()) { return Ok(); } else { return StatusCode(500, ex.ToString()); } }")]
    [InlineData("IActionResult Answer(Exception ex) { var local = environment.IsDevelopment(); if (local) return StatusCode(500, ex.ToString()); return Ok(); }")]
    [InlineData("Task Write(StreamWriter log, Exception ex) => log.WriteAsync(ex.ToString());")]
    public void Findings_ForAnErrorTheCallerMaySee_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Set(TokenValidationParameters rules) => rules.RequireSignedTokens = false;", "accepts a token that nobody signed", "leave RequireSignedTokens at true and set Authority or IssuerSigningKey")]
    [InlineData("JwtBearerOptions Set() => new JwtBearerOptions { RequireHttpsMetadata = false };", "lets the signing keys come over plain HTTP, where they can be replaced on the way", "RequireHttpsMetadata = !environment.IsDevelopment(), which refuses an Authority without https in production")]
    [InlineData("void Set(CircuitOptions options) => options.DetailedErrors = true;", "sends the details of every exception to the browser", "DetailedErrors = environment.IsDevelopment()" + OnlyInDevelopment)]
    [InlineData("void Set(WebApplication app) { app.UseDeveloperExceptionPage(); }", "shows source code and headers to everyone who causes an error", "call it inside if (environment.IsDevelopment()), and UseExceptionHandler(\"/error\") otherwise")]
    [InlineData("void Set(DbContextOptionsBuilder options) => options.EnableSensitiveDataLogging();", "writes parameter values and keys to the log", "EnableSensitiveDataLogging(environment.IsDevelopment())")]
    public void Findings_ForASettingThatOpensTheServer_NameTheSafeValue(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("void Set(JwtBearerOptions options) => options.RequireHttpsMetadata = !environment.IsDevelopment();")]
    [InlineData("void Set(JwtBearerOptions options) { if (environment.IsDevelopment()) { options.RequireHttpsMetadata = false; } }")]
    [InlineData("void SetDevelopment(JwtBearerOptions options) => options.RequireHttpsMetadata = false;")]
    [InlineData("void Set(JwtBearerOptions options) {\n#if DEBUG || true\n options.RequireHttpsMetadata = false;\n#endif\n }")]
    [InlineData("void Set(WebApplication app) { if (environment.IsDevelopment()) app.UseDeveloperExceptionPage(); }")]
    [InlineData("void Set(DbContextOptionsBuilder options, bool verbose) { options.EnableSensitiveDataLogging(verbose); options.EnableSensitiveDataLogging(false); }")]
    [InlineData("void Set(ScanOptions options) => options.DetailedErrors = true;")]
    public void Findings_ForASettingThatIsSafe_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Set(WebApplication app) { void Open(bool off) { var on = !off; if (on) app.UseDeveloperExceptionPage(); } void Close(bool on) { var off = !on; Console.WriteLine(off); } Open(true); Close(true); }")]
    [InlineData("void Set(WebApplication app) { bool on = !on; if (on) app.UseDeveloperExceptionPage(); }")]
    public void Findings_ForAGateThatLeadsBackToItself_KeepTheFinding(string member) =>
        Assert.Equal(["shows source code and headers to everyone who causes an error"], Probe.Measured(WebStubs.Controller(member)));

    [Fact]
    public void Findings_ForAPageBuiltFromItself_End() => Assert.Equal(
        ["writes text into the page as HTML, script included"],
        Probe.Measured(WebStubs.Controller("public IActionResult Run() { string text = text + text; return Content(text, \"text/html\"); }")));

    [Fact]
    public void Findings_AtReject_KeepPlainHttpMetadataAtWarn()
    {
        var probe = Probe with { Policy = """{"policy":{"rules":{"webSecurity":"reject"}}}""" };

        Assert.Equal([PolicyAction.Warn], probe.Findings(WebStubs.Controller("void Set(JwtBearerOptions options) => options.RequireHttpsMetadata = false;")).Select(static finding => finding.Action));
    }

    [Fact]
    public void Findings_ForTextBuiltIntoEval_AskForAFunction() => AssertFound(
        "ValueTask Show(IJSRuntime script, string name) => script.InvokeVoidAsync(\"eval\", $\"alert('{name}')\");",
        "runs JavaScript built from name through eval",
        "write a JavaScript function and pass name to it as an argument");

    [Theory]
    [InlineData("ValueTask Store(IJSRuntime script, string value) => script.InvokeVoidAsync(\"localStorage.setItem\", \"authToken\", value);")]
    [InlineData("ValueTask Store(ILocalStorageService storage, string value) => storage.SetItemAsync(\"authToken\", value);")]
    public void Findings_ForATokenInLocalStorage_AskForACookie(string member) =>
        AssertFound(member, "keeps authToken in localStorage, where every script on the page can read it", "keep it in a cookie with HttpOnly, Secure and SameSite that the server sets");

    [Theory]
    [InlineData("ValueTask Show(IJSRuntime script) => script.InvokeVoidAsync(\"eval\", \"window.scrollTo(0, 0)\");")]
    [InlineData("ValueTask Show(IJSRuntime script, int top) => script.InvokeVoidAsync(\"eval\", $\"window.scrollTo(0, {top})\");")]
    [InlineData("ValueTask Show(IJSRuntime script, string name) => script.InvokeVoidAsync(\"eval\", \"show(\" + JsonSerializer.Serialize(name) + \")\");")]
    [InlineData("ValueTask Show(IJSRuntime script, string name) => script.InvokeVoidAsync(\"show\", $\"Hello {name}\");")]
    [InlineData("ValueTask Store(IJSRuntime script, string value) => script.InvokeVoidAsync(\"localStorage.setItem\", \"theme\", value);")]
    public void Findings_ForAScriptCallWithNothingBuiltIn_AreNone(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForForwardedHeadersFromAnyone_AskForTheProxy() => AssertFound(
        "void Set(IServiceCollection services) => services.Configure<ForwardedHeadersOptions>(options => { options.KnownIPNetworks.Clear(); options.KnownProxies.Clear(); });",
        "believes the X-Forwarded headers of every caller, so a client can choose its own address",
        "add your proxy after the clear: options.KnownProxies.Add(IPAddress.Parse(\"10.0.0.1\"))");

    [Theory]
    [InlineData("void Set(ForwardedHeadersOptions options) { options.KnownIPNetworks.Clear(); options.KnownProxies.Clear(); options.KnownProxies.Add(System.Net.IPAddress.Loopback); }")]
    [InlineData("void Set(ForwardedHeadersOptions options) { options.KnownIPNetworks.Clear(); options.KnownProxies.Clear(); Fill(options); } void Fill(ForwardedHeadersOptions options) { }")]
    [InlineData("void Set(ForwardedHeadersOptions options) { options.KnownIPNetworks.Clear(); options.KnownProxies.Clear(); options.ForwardedHeaders = ForwardedHeaders.None; }")]
    [InlineData("void Set(ForwardedHeadersOptions options) => options.KnownProxies.Clear();")]
    public void Findings_ForForwardedHeadersFromAKnownProxy_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Set(IServiceCollection services) { services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(\"keys\")); }")]
    [InlineData("void Set(IServiceCollection services) => services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(\"keys\"));")]
    public void Findings_ForPlainDataProtectionKeys_AskForProtection(string member) => AssertFound(
        member,
        "stores the data protection keys as plain text, and they sign every login cookie",
        "add .ProtectKeysWithCertificate(certificate) to the chain");

    [Theory]
    [InlineData("void Set(IServiceCollection services) { services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(\"keys\")).ProtectKeysWithCertificate(\"ab\"); }")]
    [InlineData("IDataProtectionBuilder Set(IServiceCollection services) => services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(\"keys\"));")]
    public void Findings_ForProtectedDataProtectionKeys_AreNone(string member) => AssertSilent(member);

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
