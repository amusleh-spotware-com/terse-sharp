using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AspNetCoreRuleTests
{
    private const string WrittenFirst = "the response is written before next runs, so what follows cannot set a status or a header";

    private const string WriteLast = "end the middleware with return after the write, or leave the writing to what follows";

    private const string LateHeader = "sets a response header after next, when the response has usually started";

    private const string HeaderFirst = "set it before next, or inside context.Response.OnStarting(...)";

    private const string NoAuthenticationType = "the identity has no authentication type, so IsAuthenticated is false";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.AspNetCore) { Others = [AspNetStubs.Web, AspNetStubs.Extensions, AspNetStubs.App] };

    [Theory]
    [InlineData("IResult Run(int id) { if (id < 0) Results.BadRequest(); return Results.Ok(id); }", "Results.BadRequest() is created and never returned, so the client never sees it", "return Results.BadRequest() from the handler")]
    [InlineData("IActionResult Run(int id) { if (id < 0) { new BadRequestResult(); } return new ObjectResult(); }", "new BadRequestResult() is created and never returned, so the client never sees it", "return new BadRequestResult() from the handler")]
    [InlineData("void Run() => Results.BadRequest();", "Results.BadRequest() is created and never returned, so the client never sees it", "return Results.BadRequest() from the handler")]
    [InlineData("IResult Run(Task<int> work) => Results.Ok(work);", "Results.Ok gets the task work, not its result", "pass its result: make Run async and await work")]
    [InlineData("IResult Run(ValueTask<int> work) => TypedResults.Ok(work);", "TypedResults.Ok gets the task work, not its result", "pass its result: make Run async and await work")]
    [InlineData("async Task<IResult> Run(Task<int> work, bool ready) { await Task.Yield(); return Results.Ok(ready ? work : Task.FromResult(1)); }", "Results.Ok gets the task ready ? work : Task.FromResult(1), not its result", "pass its result: await (ready ? work : Task.FromResult(1))")]
    [InlineData("IResult Run(int id, string name) => Results.Ok((id, name));", "Results.Ok gets a tuple, whose fields JSON leaves out, so the client reads {}", "pass a record or an anonymous type with one property per value")]
    [InlineData("IResult Run() { using var file = File.OpenRead(\"a\"); return Results.Stream(file); }", "file is closed when the method returns, before the response is written", "drop the using of file, the result closes it once it is sent")]
    [InlineData("IActionResult Run() { using (var file = File.OpenRead(\"a\")) { return new FileStreamResult(file, \"text/plain\"); } }", "file is closed when the method returns, before the response is written", "drop the using of file, the result closes it once it is sent")]
    public void Findings_ForAResultTheClientNeverGets_SayWhy(string member, string measured, string fix) => AssertFinding(Member(member), measured, fix);

    [Fact]
    public void Findings_ForABaseAddressWithoutASlash_OnlyWarn() => AssertWarning(
        Member("Task<string> Run(HttpClient client) { client.BaseAddress = new Uri(\"https://shop.test/api\"); return client.GetStringAsync(\"api/users\"); }"),
        "a relative address replaces the last part of https://shop.test/api, because it has no slash at the end",
        "new Uri(\"https://shop.test/api/\")");

    [Theory]
    [InlineData("IResult Run(int id) { if (id < 0) return Results.BadRequest(); return Results.Ok(id); }")]
    [InlineData("sealed class Journal { public void Ok(string text) { } } void Run(Journal journal) { journal.Ok(\"done\"); }")]
    [InlineData("sealed class Journal { public void Ok(Task work) { } } void Run(Journal journal, Task work) => journal.Ok(work);")]
    [InlineData("async Task<IResult> Run(Task<int> work) => Results.Ok(await work);")]
    [InlineData("IResult Run(int id, string name) => Results.Ok(new { id, name });")]
    [InlineData("IResult Run() { var file = File.OpenRead(\"a\"); return Results.Stream(file); }")]
    [InlineData("sealed class Copies { public string Stream(Stream source) => source.ToString()!; } string Run(Copies copies) { using var file = File.OpenRead(\"a\"); return copies.Stream(file); }")]
    public void Findings_ForAResultThatIsSent_AreNone(string member) => AssertSilent(Member(member));

    [Theory]
    [InlineData("app.UseAuthorization(); app.UseAuthentication();", "UseAuthorization runs before UseAuthentication, so every request is still anonymous there", "move UseAuthorization below UseAuthentication")]
    [InlineData("app.UseRouting().UseAuthorization().UseAuthentication();", "UseAuthorization runs before UseAuthentication, so every request is still anonymous there", "move UseAuthorization below UseAuthentication")]
    [InlineData("app.UseAuthentication(); app.UseAuthorization(); app.UseCors();", "UseAuthorization runs before UseCors, so a refused request gets no CORS header", "move UseAuthorization below UseCors")]
    [InlineData("app.UseAuthentication(); app.UseAntiforgery(); app.UseAuthorization();", "UseAntiforgery runs before UseAuthorization, so the token is checked before the user is known", "move UseAntiforgery below UseAuthorization")]
    [InlineData("app.UseRateLimiter(); app.UseRouting(); app.MapGet(\"/\", () => 1).RequireRateLimiting(\"slow\");", "UseRateLimiter runs before UseRouting, so the limits of single endpoints are ignored", "move UseRateLimiter below UseRouting")]
    public void Findings_ForAPipelineInTheWrongOrder_NameTheMove(string body, string measured, string fix) => AssertFinding(Pipeline(body), measured, fix);

    [Theory]
    [InlineData("app.UseRouting(); app.UseCors(); app.UseAuthentication(); app.UseAuthorization(); app.UseAntiforgery();")]
    [InlineData("app.UseAuthorization();")]
    [InlineData("if (app.Environment.IsDevelopment()) { app.UseAuthentication(); } app.UseAuthorization(); app.UseAuthentication();")]
    [InlineData("app.UseAuthorization(); other.UseAuthentication();")]
    [InlineData("app.UseRateLimiter(); app.UseRouting();")]
    public void Findings_ForAPipelineInOrder_AreNone(string body) => AssertSilent(Pipeline(body));

    [Fact]
    public void Findings_ForTopLevelStatements_ReadTheOrder() =>
        Assert.Equal(
            ["UseAuthorization runs before UseAuthentication, so every request is still anonymous there"],
            Probe.Measured(AspNetStubs.Usings + "var app = new WebApplication();\napp.UseAuthorization();\napp.UseAuthentication();\n"));

    [Theory]
    [InlineData("app.Use(async (context, next) => { await context.Response.WriteAsync(\"hi\"); await next(context); });")]
    [InlineData("app.Use(async (context, next) => { await context.Response.WriteAsJsonAsync(4); await next(); });")]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path is \"/\") { await context.Response.WriteAsync(\"hi\"); } await next(context); });")]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path is \"/\") context.Response.StatusCode = 200; else await context.Response.WriteAsync(\"hi\"); await next.Invoke(context); });")]
    public void Findings_ForAWriteBeforeNext_NameIt(string body) => AssertFinding(Pipeline(body), WrittenFirst, WriteLast);

    [Theory]
    [InlineData("app.Use(async (context, next) => { await next(context); context.Response.Headers[\"X-Time\"] = \"4\"; });")]
    [InlineData("app.Use(async (context, next) => { await next(context); if (context.Response.StatusCode is 200) { context.Response.Headers.Append(\"X-Time\", \"4\"); } });")]
    [InlineData("app.Use(async (context, next) => { await next(context); context.Response.Headers.ETag = \"4\"; });")]
    public void Findings_ForAHeaderAfterNext_Warn(string body) => AssertWarning(Pipeline(body), LateHeader, HeaderFirst);

    [Theory]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path is \"/\") { await context.Response.WriteAsync(\"hi\"); return; } await next(context); });")]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path is \"/\") { await context.Response.WriteAsync(\"hi\"); } else { await next(context); } });")]
    [InlineData("app.Use(async (context, next) => { await next(context); await context.Response.WriteAsync(\"bye\"); });")]
    [InlineData("app.Use(async (context, next) => { context.Response.Body = new MemoryStream(); await context.Response.WriteAsync(\"hi\"); await next(context); });")]
    [InlineData("app.Use(async (context, next) => { if (context.Request.Path is \"/\") { await context.Response.WriteAsync(\"hi\"); } if (context.Response.HasStarted) return; await next(context); });")]
    [InlineData("app.Use(async (context, next) => { context.Response.Headers[\"X-Time\"] = \"4\"; await next(context); });")]
    [InlineData("app.Use(async (context, next) => { await next(context); if (!context.Response.HasStarted) { context.Response.Headers[\"X-Time\"] = \"4\"; } });")]
    public void Findings_ForAMiddlewareInOrder_AreNone(string body) => AssertSilent(Pipeline(body));

    [Theory]
    [InlineData("sealed class Sync(Shop shop) : BackgroundService { protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(shop.SaveChanges(), token); }", "Sync is created once and keeps the scoped Shop shop", "take IServiceScopeFactory and resolve Shop in a scope of its own for each run")]
    [InlineData("sealed class Sync : BackgroundService { public Sync(IOptionsSnapshot<MailOptions> options) { } protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(1, token); }", "Sync is created once and keeps the scoped IOptionsSnapshot<MailOptions> options", "take IOptionsMonitor and read CurrentValue where it is needed")]
    [InlineData("sealed class Audit(RequestDelegate next, Shop shop) { public Task InvokeAsync(HttpContext context) { shop.SaveChanges(); return next(context); } }", "Audit is created once and keeps the scoped Shop shop", "make shop a parameter of InvokeAsync, which gets a new one per request")]
    [InlineData("sealed class Sync : BackgroundService { public override Task StartAsync(CancellationToken token) => Task.CompletedTask; protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(1, token); }", "StartAsync does not call the base method, so ExecuteAsync never runs", "return base.StartAsync(token) at the end")]
    [InlineData("sealed class Sync : BackgroundService { public override async Task StartAsync(CancellationToken token) { await Task.Delay(1, token); } protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(1, token); }", "StartAsync does not call the base method, so ExecuteAsync never runs", "await base.StartAsync(token) at the end")]
    [InlineData("internal sealed class OrdersController : ControllerBase { public IActionResult Get() => BadRequest(); }", "OrdersController is not public, so its routes answer 404", "declare OrdersController public, and switch CA1515 off for controllers")]
    [InlineData("public sealed class Chat : Hub { public Task Send(string text) => Task.CompletedTask; public Task Send(string text, string group) => Task.CompletedTask; }", "Chat has two hub methods named Send, which SignalR refuses", "rename one of them, a hub method has no overloads")]
    [InlineData("public sealed class Chat : Hub { public Task Send(string text) => Task.CompletedTask; [HubMethodName(\"send\")] public Task SendToGroup(string text, string group) => Task.CompletedTask; }", "Chat has two hub methods named send, which SignalR refuses", "rename one of them, a hub method has no overloads")]
    public void Findings_ForATypeTheFrameworkMisreads_NameIt(string type, string measured, string fix) => AssertFinding(AspNetStubs.Usings + type, measured, fix);

    [Theory]
    [InlineData("sealed class Report(Shop shop) { public int Run() => shop.SaveChanges(); }")]
    [InlineData("sealed class Audit(RequestDelegate next) { public Task InvokeAsync(HttpContext context, Shop shop) { shop.SaveChanges(); return next(context); } }")]
    [InlineData("sealed class Sync(IOptionsMonitor<MailOptions> options) : BackgroundService { protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(options.CurrentValue.Host.Length, token); }")]
    [InlineData("sealed class Sync : BackgroundService { public override Task StartAsync(CancellationToken token) => base.StartAsync(token); protected override Task ExecuteAsync(CancellationToken token) => Task.Delay(1, token); }")]
    [InlineData("sealed class Sync : BackgroundService { public override Task StartAsync(CancellationToken token) => Task.Delay(1, token); protected override Task ExecuteAsync(CancellationToken token) => Task.CompletedTask; }")]
    [InlineData("sealed class Sync : IHostedService { public Task StartAsync(CancellationToken token) => Task.CompletedTask; public Task StopAsync(CancellationToken token) => Task.CompletedTask; }")]
    [InlineData("public sealed class OrdersController : ControllerBase { }")]
    [InlineData("internal abstract class ShopController : ControllerBase { }")]
    [InlineData("internal sealed class GameController : IDisposable { public void Dispose() { } }")]
    [InlineData("internal sealed class OrdersController : ControllerBase { } internal sealed class InternalControllerFeatureProvider { }")]
    [InlineData("public sealed class Chat : Hub { public Task Send(string text) => Task.CompletedTask; private Task Send(string text, string group) => Task.CompletedTask; }")]
    [InlineData("public sealed class Chat : Hub { public Task Send(string text) => Task.CompletedTask; [HubMethodName(\"SendToGroup\")] public Task Send(string text, string group) => Task.CompletedTask; }")]
    public void Findings_ForATypeTheFrameworkExpects_AreNone(string type) => AssertSilent(AspNetStubs.Usings + type);

    [Theory]
    [InlineData("void Run(HttpContext context) { _ = Task.Run(() => Console.WriteLine(context.TraceIdentifier)); }", "context is used in a Task.Run nobody awaits, after its request may have ended", "copy what the work needs from context into locals before Task.Run")]
    [InlineData("void Run(Shop shop) { Task.Run(() => shop.SaveChanges()); }", "shop is used in a Task.Run nobody awaits, after its request may have ended", "create a scope from IServiceScopeFactory inside the work and resolve Shop there")]
    [InlineData("void Run(HttpContext context) => Task.Run(() => Console.WriteLine(context.TraceIdentifier));", "context is used in a Task.Run nobody awaits, after its request may have ended", "copy what the work needs from context into locals before Task.Run")]
    [InlineData("void Run(Shop shop) => _ = Task.Run(() => shop.SaveChanges());", "shop is used in a Task.Run nobody awaits, after its request may have ended", "create a scope from IServiceScopeFactory inside the work and resolve Shop there")]
    [InlineData("void Run(IServiceCollection services) { services.AddSingleton<Worker>(); services.AddHostedService<Worker>(); }", "Worker is registered twice, so the hosted one and the injected one are two objects", "AddHostedService(provider => provider.GetRequiredService<Worker>())")]
    [InlineData("void Run(IServiceCollection services) => services.AddSingleton<IWorker, Worker>().AddHostedService<Worker>();", "Worker is registered twice, so the hosted one and the injected one are two objects", "AddHostedService(provider => (Worker)provider.GetRequiredService<IWorker>())")]
    [InlineData("void Run(IServiceCollection services) { services.AddHttpClient<Api>(client => { }); services.AddScoped<Api>(); }", "AddScoped<Api> comes after AddHttpClient and wins, so Api gets an HttpClient without its settings", "delete AddScoped<Api>(), AddHttpClient registers it already")]
    [InlineData("void Run(WebApplicationBuilder builder) { var app = builder.Build(); builder.Services.AddScoped<Shop>(); }", "builder.Services.AddScoped<Shop> comes after builder.Build(), which closes the service collection, so it throws", "move it above builder.Build()")]
    [InlineData("void Run(HttpClient client) => client.BaseAddress = new Uri(\"https://shop.test/api\");", "a relative address replaces the last part of https://shop.test/api, because it has no slash at the end", "new Uri(\"https://shop.test/api/\")")]
    [InlineData("HttpClient Run() => new() { BaseAddress = new(\"https://shop.test/api/v1.0\") };", "a relative address replaces the last part of https://shop.test/api/v1.0, because it has no slash at the end", "new Uri(\"https://shop.test/api/v1.0/\")")]
    [InlineData("bool Run(IConfiguration settings) => settings.GetSection(\"Mail\") is not null;", "settings.GetSection(\"Mail\") is never null, a missing section comes back empty", "ask settings.GetSection(\"Mail\").Exists() instead")]
    [InlineData("void Run(IConfiguration settings) { var mail = settings.GetSection(\"Mail\"); if (mail == null) throw new InvalidOperationException(); }", "settings.GetSection(\"Mail\") is never null, a missing section comes back empty", "ask mail.Exists() instead")]
    [InlineData("IConfigurationSection Run(IConfiguration settings) => settings.GetSection(\"Mail\") ?? throw new InvalidOperationException();", "settings.GetSection(\"Mail\") is never null, a missing section comes back empty", "ask settings.GetSection(\"Mail\").Exists() instead")]
    [InlineData("void Run(WebApplication app) => app.UseCors(policy => policy.SetIsOriginAllowed(_ => true).AllowAnyHeader().AllowCredentials());", "every site may send requests with the cookies of the user", "name the origins: WithOrigins(\"https://app.example.com\")")]
    public void Findings_ForASetupThatFailsLater_SayHow(string member, string measured, string fix) => AssertFinding(Member(member), measured, fix);

    [Theory]
    [InlineData("async Task Run(HttpContext context) => await Task.Run(() => Console.WriteLine(context.TraceIdentifier));")]
    [InlineData("Task Run(HttpContext context) => Task.Run(() => Console.WriteLine(context.TraceIdentifier));")]
    [InlineData("void Run(HttpContext context) { var trace = context.TraceIdentifier; _ = Task.Run(() => Console.WriteLine(trace)); }")]
    [InlineData("void Run() { _ = Task.Run(() => { var shop = new Shop(); shop.SaveChanges(); }); }")]
    [InlineData("void Run() { var shop = new Shop(); _ = Task.Run(() => shop.SaveChanges()); }")]
    [InlineData("void Run(IServiceCollection services) { services.AddSingleton<Worker>(); services.AddHostedService(provider => provider.GetRequiredService<Worker>()); }")]
    [InlineData("void Run(IServiceCollection services, IServiceCollection others) { services.AddSingleton<Worker>(); others.AddHostedService<Worker>(); }")]
    [InlineData("void Run(IServiceCollection services) { services.AddHttpClient<IApi, Api>(client => { }); services.AddScoped<IApi, FakeApi>(); }")]
    [InlineData("void Run(IServiceCollection services) { services.AddScoped<Api>(); services.AddHttpClient<Api>(client => { }); }")]
    [InlineData("void Run(WebApplicationBuilder builder) { builder.Services.AddScoped<Shop>(); var app = builder.Build(); }")]
    [InlineData("void Run(WebApplicationBuilder builder, bool isTool) { if (isTool) { builder.Build(); return; } builder.Services.AddScoped<Shop>(); }")]
    [InlineData("void Run() { var builder = new WebApplicationBuilder(); builder.Build(); builder = new WebApplicationBuilder(); builder.Services.AddScoped<Shop>(); }")]
    [InlineData("void Run(HttpClient client) => client.BaseAddress = new Uri(\"https://shop.test/api/\");")]
    [InlineData("void Run(HttpClient client) => client.BaseAddress = new Uri(\"https://shop.test\");")]
    [InlineData("void Run(HttpClient client, string address) => client.BaseAddress = new Uri(address);")]
    [InlineData("Task Run(HttpClient client) { client.BaseAddress = new Uri(\"https://shop.test/graphql\"); return client.PostAsync(\"\", null); }")]
    [InlineData("sealed class Link { public Uri? BaseAddress { get; set; } } void Run(Link link) => link.BaseAddress = new Uri(\"https://shop.test/api\");")]
    [InlineData("bool Run(IConfiguration settings) => settings.GetSection(\"Mail\").Value is not null;")]
    [InlineData("sealed class Page { public string? GetSection(string name) => null; } bool Run(Page page) => page.GetSection(\"Mail\") is null;")]
    [InlineData("void Run(WebApplication app) => app.UseCors(policy => policy.SetIsOriginAllowed(_ => true).AllowAnyHeader());")]
    [InlineData("void Run(WebApplication app) => app.UseCors(policy => policy.SetIsOriginAllowed(origin => origin.Length > 9).AllowCredentials());")]
    [InlineData("void Run(WebApplication app) { if (app.Environment.IsDevelopment()) { app.UseCors(policy => policy.SetIsOriginAllowed(_ => true).AllowCredentials()); } }")]
    [InlineData("void Run(WebApplication app) => app.MapGet(\"/\", ([AsParameters] SearchFilter filter) => filter.Page);")]
    [InlineData("void Run(WebApplication app) => app.MapGet(\"/\", (PointQuery point) => point.X);")]
    [InlineData("void Run(WebApplication app) => app.MapGet(\"/\", (Clock clock, OrderFilter filter) => clock.Hour + filter.Name.Length);")]
    [InlineData("void Run(WebApplication app) => app.MapPost(\"/\", (SearchFilter filter) => filter.Page);")]
    public void Findings_ForASetupThatWorks_AreNone(string member) => AssertSilent(Member(member));

    [Theory]
    [InlineData("ClaimsPrincipal Run(List<Claim> claims) => new(new ClaimsIdentity(claims));", NoAuthenticationType, "new ClaimsIdentity(claims, scheme), where scheme is the name of the authentication scheme")]
    [InlineData("ClaimsPrincipal Run(Claim[] claims) { var identity = new ClaimsIdentity(claims); return new ClaimsPrincipal(identity); }", NoAuthenticationType, "new ClaimsIdentity(claims, scheme), where scheme is the name of the authentication scheme")]
    [InlineData("void Run(IServiceCollection services) { services.AddOptions<MailOptions>().Validate(mail => mail.Host.Length > 0).ValidateDataAnnotations(); }", "MailOptions is checked when it is first read, not when the application starts", "end the chain with .ValidateOnStart()")]
    [InlineData("void Run(IServiceCollection services) => services.AddOptions<MailOptions>().ValidateDataAnnotations();", "MailOptions is checked when it is first read, not when the application starts", "end the chain with .ValidateOnStart()")]
    [InlineData("void Run(IServiceCollection services, WebApplication app) { services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(json => { }); app.MapGet(\"/\", () => 1); }", "configures the JsonOptions of controllers, which minimal API endpoints never read", "call services.ConfigureHttpJsonOptions(...) instead")]
    [InlineData("public sealed class PetsController : ControllerBase { public Task<int> GetAsync() => Task.FromResult(4); public IActionResult Add() => CreatedAtAction(nameof(GetAsync), 4); }", "GetAsync is routed as Get, so CreatedAtAction finds no route", "pass \"Get\", or set SuppressAsyncSuffixInActionNames to false")]
    [InlineData("void Run(WebApplication app) => app.MapGet(\"/\", (SearchFilter filter) => filter.Page);", "MapGet would read filter, a SearchFilter, from the body, so the application fails when it builds the endpoint", "[AsParameters] SearchFilter filter")]
    [InlineData("static int Find(SearchFilter filter) => filter.Page; void Run(WebApplication app) => app.MapGet(\"/\", Find);", "MapGet would read filter, a SearchFilter, from the body, so the application fails when it builds the endpoint", "[AsParameters] SearchFilter filter")]
    public void Findings_ForASetupThatIsOftenWrong_Warn(string member, string measured, string fix) => AssertWarning(Member(member), measured, fix);

    [Theory]
    [InlineData("ClaimsPrincipal Run() => new(new ClaimsIdentity());")]
    [InlineData("ClaimsPrincipal Run(List<Claim> claims) => new(new ClaimsIdentity(claims, \"Cookies\"));")]
    [InlineData("sealed class Descriptor { public ClaimsIdentity? Subject { get; set; } } Descriptor Run(List<Claim> claims) => new() { Subject = new ClaimsIdentity(claims) };")]
    [InlineData("void Run(IServiceCollection services) { services.AddOptions<MailOptions>().ValidateDataAnnotations().ValidateOnStart(); }")]
    [InlineData("OptionsBuilder<MailOptions> Run(IServiceCollection services) => services.AddOptions<MailOptions>().ValidateDataAnnotations();")]
    [InlineData("void Run(IServiceCollection services, WebApplication app) { services.AddControllers(); services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(json => { }); app.MapGet(\"/\", () => 1); }")]
    [InlineData("void Run(IServiceCollection services) { services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(json => { }); }")]
    [InlineData("public sealed class PetsController : ControllerBase { public int Get() => 4; public IActionResult Add() => CreatedAtAction(nameof(Get), 4); }")]
    [InlineData("public sealed class PetsController : ControllerBase { [ActionName(\"GetAsync\")] public Task<int> GetAsync() => Task.FromResult(4); public IActionResult Add() => CreatedAtAction(nameof(GetAsync), 4); }")]
    public void Findings_ForASetupThatIsFine_AreNone(string member) => AssertSilent(Member(member));

    private static void AssertFinding(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertWarning(string source, string measured, string fix)
    {
        var refusing = Probe with { Policy = """{"policy":{"rules":{"aspNetCore":{"action":"reject"}}}}""" };

        Assert.Empty(refusing.Errors(source));

        var finding = Assert.Single(refusing.Findings(source));

        Assert.Equal((measured, fix, PolicyAction.Warn), (finding.Measured, finding.Fix, finding.Action));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Pipeline(string body) => Member("void Run(WebApplication app, WebApplication other) { " + body + " }");

    private static string Member(string member) => AspNetStubs.Usings + "public sealed class Sample { " + member + " }\n";
}
