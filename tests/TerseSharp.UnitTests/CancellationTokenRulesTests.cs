using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CancellationTokenRulesTests
{
    private const string HttpContext = "namespace Microsoft.AspNetCore.Http { public abstract class HttpContext { public System.Threading.CancellationToken RequestAborted { get; set; } } }";

    private static readonly CodeRuleProbe Forward = new(PolicyRule.CancellationToken) { Others = [HttpContext] };

    private static readonly CodeRuleProbe Accept = new(PolicyRule.AcceptToken);

    private static readonly CodeRuleProbe Explicit = new(PolicyRule.ExplicitNoToken);

    [Theory]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Delay(10); }", "stop")]
    [InlineData("async Task Run(CancellationTokenSource source) { var stop = source.Token; await Task.Delay(10); }", "stop")]
    [InlineData("async Task Run() { using var limit = new CancellationTokenSource(100); await Task.Delay(10); }", "limit.Token")]
    [InlineData("async Task Run(ParallelOptions options) { await Task.Delay(10); }", "options.CancellationToken")]
    [InlineData("async Task Run(Microsoft.AspNetCore.Http.HttpContext context) { await Task.Delay(10); }", "context.RequestAborted")]
    [InlineData("Func<Task> Run(CancellationToken stop) => async () => await Task.Delay(10);", "stop")]
    [InlineData("async Task Run(CancellationToken stop) { using var both = CancellationTokenSource.CreateLinkedTokenSource(stop); await Task.Delay(10); }", "both.Token")]
    public void Findings_ForATokenThatIsNotPassedOn_NamesTheTokenInReach(string member, string token) =>
        AssertFound(Forward, Class(member), "calls Task.Delay without the token " + token, "add the argument cancellationToken: " + token);

    [Theory]
    [InlineData("async Task Run(string path, CancellationToken stop) { await File.ReadAllTextAsync(path); }", "calls File.ReadAllTextAsync without the token stop", "add the argument cancellationToken: stop")]
    [InlineData("async Task Run(IAsyncEnumerable<int> items, CancellationToken stop) { await foreach (var item in items) { } }", "reads items without the token stop", "await foreach over items.WithCancellation(stop)")]
    [InlineData("async Task Run(Db db, string sql, CancellationToken stop) { await db.ExecuteSqlRawAsync(sql, 1, stop); }", "passes stop as a value of parameters, not as the token", "put the values in one collection and pass stop after it")]
    public void Findings_ForATokenThatDoesNotArrive_NamesTheCorrectCall(string member, string measured, string fix) => AssertFound(Forward, Class(member), measured, fix);

    [Theory]
    [InlineData("set.FindAsync(id)", "put the values in one collection and pass stop after it")]
    [InlineData("set.FindAsync(id, 2)", "put the values in one collection and pass stop after it")]
    [InlineData("set.FindAsync(new object[] { id })", "add the argument cancellationToken: stop")]
    public void Findings_ForACallThatGathersItsValues_AskForOneCollection(string call, string fix) => AssertFound(
        Forward,
        Class("sealed class Set { public Task<int> FindAsync(params object?[]? keys) => Task.FromResult(0); public Task<int> FindAsync(object?[]? keys, CancellationToken cancellationToken) => Task.FromResult(0); } async Task Run(Set set, int id, CancellationToken stop) { await " + call + "; }"),
        "calls set.FindAsync without the token stop",
        fix);

    [Theory]
    [InlineData("shell.RunAsync(\"a\", \"b\")", "calls shell.RunAsync without the token stop")]
    [InlineData("shell.SendAsync(1, stop)", "passes stop as a value of values, not as the token")]
    public void Findings_ForAnOverloadThatTakesTheTokenFirst_PutItBeforeTheValues(string call, string measured) => AssertFound(
        Forward,
        Class("sealed class Shell { public Task RunAsync(params string[] args) => Task.CompletedTask; public Task RunAsync(CancellationToken token, params string[] args) => Task.CompletedTask; public Task SendAsync(params object[] values) => Task.CompletedTask; public Task SendAsync(CancellationToken token, params object[] values) => Task.CompletedTask; } async Task Run(Shell shell, CancellationToken stop) { await " + call + "; }"),
        measured,
        "pass stop before the values");

    [Theory]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Delay(10, stop); }")]
    [InlineData("async Task Run() { await Task.Delay(10); }")]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Yield(); }")]
    [InlineData("async Task Run(CancellationToken stop) { try { } finally { await Task.Delay(10); } }")]
    [InlineData("async Task Run(CancellationToken stop) { try { } catch (IOException) { await Task.Delay(10); } }")]
    [InlineData("readonly CancellationToken stop; async ValueTask DisposeAsync() { await Task.Delay(10); }")]
    [InlineData("void Run(CancellationToken stop) { _ = Task.Delay(10); }")]
    [InlineData("Task Run(CancellationToken stop) => Task.Run(() => { });")]
    [InlineData("async Task Load(CancellationToken stop) { stop.ThrowIfCancellationRequested(); await Load(); } Task Load() => Task.CompletedTask;")]
    [InlineData("Func<Task> Run(CancellationToken stop) => static async () => await Task.Delay(10);")]
    [InlineData("readonly CancellationToken stop; static async Task Run() { await Task.Delay(10); }")]
    [InlineData("readonly CancellationToken first; readonly CancellationToken second; async Task Run() { await Task.Delay(10); }")]
    [InlineData("async Task Run() { using var stop = new CancellationTokenSource(); await Task.Delay(10); await stop.CancelAsync(); }")]
    [InlineData("CancellationTokenSource? stop; async Task Run() { await Task.Delay(10); }")]
    [InlineData("async Task Run(OperationCanceledException failure) { await Task.Delay(10); }")]
    [InlineData("async Task Run() { await Task.Delay(10); var stop = new CancellationToken(); }")]
    [InlineData("async Task Run(Db db, string sql, List<object> values, CancellationToken stop) { await db.ExecuteSqlRawAsync(sql, values, stop); }")]
    [InlineData("async Task Run(Db db, CancellationToken stop) { await db.LogAsync(stop); }")]
    [InlineData("async Task Run(CancellationToken stop) { var items = Read(stop); await foreach (var item in items) { } } static async IAsyncEnumerable<int> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken stop) { await Task.Delay(1, stop); yield return 1; }")]
    public void Findings_ForATokenThatArrivesOrMustNot_IsSilent(string member) => AssertSilent(Forward, Class(member));

    [Theory]
    [InlineData("class Sample { public async Task Run() { await Task.Delay(10); } }", "add CancellationToken cancellationToken as the last parameter of Run")]
    [InlineData("public class Sample { async Task Run() { await Task.Delay(10); } }", "add CancellationToken cancellationToken as the last parameter of Run")]
    [InlineData("public class Sample { public async Task Run() { await Task.Delay(10); } }", "add CancellationToken cancellationToken = default as the last parameter of Run")]
    public void Findings_ForAnAsyncMethodThatCannotBeCancelled_AsksForTheParameter(string type, string fix) =>
        AssertFound(Accept, Usings + type, "Run calls Task.Delay, which takes a token, and has none to pass", fix);

    [Theory]
    [InlineData("class Sample { async Task Run(CancellationToken stop) { await Task.Delay(10); } }")]
    [InlineData("class Sample { async Task Run() { await Task.Yield(); } }")]
    [InlineData("class Sample { Task Run() => Task.Delay(10); }")]
    [InlineData("class Sample { async Task Run() { try { } finally { await Task.Delay(10); } } }")]
    [InlineData("class Root { public virtual Task Run() => Task.CompletedTask; } class Sample : Root { public override async Task Run() { await Task.Delay(10); } }")]
    [InlineData("interface IJob { Task Run(); } class Sample : IJob { public async Task Run() { await Task.Delay(10); } }")]
    [InlineData("interface IJob { Task Run(); } class Sample : IJob { async Task IJob.Run() { await Task.Delay(10); } }")]
    [InlineData("class Sample { async void OnChanged(object sender, EventArgs change) { await Task.Delay(10); } }")]
    [InlineData("class Sample { async Task OnChanged(object sender, EventArgs change) { await Task.Delay(10); } }")]
    [InlineData("class Sample { static async Task Main() { await Task.Delay(10); } }")]
    [InlineData("class FactAttribute : Attribute { } class Sample { [Fact] public async Task Run() { await Task.Delay(10); } }")]
    [InlineData("class Sample { async Task Run(params int[] ids) { await Task.Delay(10); } }")]
    public void Findings_ForAMethodWhoseSignatureIsFixedOrFine_IsSilent(string type) => AssertSilent(Accept, Usings + type);

    [Theory]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Delay(10, CancellationToken.None); }", "CancellationToken.None")]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Delay(10, default); }", "default")]
    [InlineData("async Task Run(CancellationToken stop) { await Task.Delay(10, default(CancellationToken)); }", "default(CancellationToken)")]
    public void Findings_ForAnExplicitNoToken_NamesTheTokenInReach(string member, string none) =>
        AssertFound(Explicit, Class(member), "passes " + none + " while the token stop is in reach", "pass stop, or keep " + none + " when this work must finish");

    [Theory]
    [InlineData("async Task Run() { await Task.Delay(10, CancellationToken.None); }")]
    [InlineData("async Task Run(CancellationToken stop) { try { } finally { await Task.Delay(10, CancellationToken.None); } }")]
    [InlineData("Task Run(Task work, CancellationToken stop) => work.ContinueWith(done => { }, CancellationToken.None);")]
    [InlineData("int Run(CancellationToken stop) => Math.Abs(default);")]
    public void Findings_ForAnExplicitNoTokenThatIsMeant_IsSilent(string member) => AssertSilent(Explicit, Class(member));

    private static void AssertFound(CodeRuleProbe probe, string source, string measured, string fix)
    {
        Assert.Empty(probe.Errors(source));

        var finding = Assert.Single(probe.Findings(source));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(CodeRuleProbe probe, string source)
    {
        Assert.Empty(probe.Errors(source));
        Assert.Empty(probe.Measured(source));
    }

    private const string Usings = "using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks; ";

    private const string Db = " sealed class Db { public Task<int> ExecuteSqlRawAsync(string sql, params object[] parameters) => Task.FromResult(0); public Task<int> ExecuteSqlRawAsync(string sql, IEnumerable<object> parameters, CancellationToken cancellationToken = default) => Task.FromResult(0); public Task LogAsync(params object[] values) => Task.CompletedTask; }";

    private static string Class(string member) => Usings + "class Sample { " + member + Db + " }";

    [Theory]
    [InlineData("readonly CancellationToken stop; async Task Run(string path) { await File.ReadAllTextAsync(path); }", "stop")]
    [InlineData("readonly CancellationTokenSource stop = new(); async Task Run(string path) { await File.ReadAllTextAsync(path); }", "stop.Token")]
    [InlineData("Microsoft.AspNetCore.Http.HttpContext HttpContext => null!; async Task Run(string path) { await File.ReadAllTextAsync(path); }", "HttpContext.RequestAborted")]
    public void Findings_ForATokenHeldByAMember_NamesIt(string member, string token) =>
        AssertFound(Forward, Class(member), "calls File.ReadAllTextAsync without the token " + token, "add the argument cancellationToken: " + token);

    [Theory]
    [InlineData("async Task Run(CancellationToken stop) { using var both = CancellationTokenSource.CreateLinkedTokenSource(stop); await Task.Delay(10, stop); }")]
    [InlineData("readonly CancellationTokenSource stop = new(); async Task Run() { await Task.Delay(10); }")]
    [InlineData("Microsoft.AspNetCore.Http.HttpContext HttpContext => null!; async Task Run() { await Task.Delay(10); }")]
    [InlineData("\n#nullable disable\nCancellationTokenSource stop = new();\n#nullable restore\nasync Task Run(string path) { await File.ReadAllTextAsync(path); }")]
    [InlineData("readonly CancellationToken none = CancellationToken.None; async Task Run(string path) { await File.ReadAllTextAsync(path); }")]
    public void Findings_ForATokenThatWouldChangeTheWork_IsSilent(string member) => AssertSilent(Forward, Class(member));

    [Theory]
    [InlineData("readonly CancellationTokenSource stop = new(); async Task Run() { await Task.Delay(10, CancellationToken.None); }")]
    [InlineData("async Task Run() { using var limit = new CancellationTokenSource(100); await Task.Delay(10, CancellationToken.None); }")]
    [InlineData("void Run(TaskCompletionSource work, CancellationToken stop) { work.TrySetCanceled(CancellationToken.None); }")]
    public void Findings_ForAnExplicitNoTokenBesideAnOwnSource_IsSilent(string member) => AssertSilent(Explicit, Class(member));

    [Fact]
    public void Findings_ForABenchmark_IsSilent() =>
        AssertSilent(Accept, Usings + "class BenchmarkAttribute : Attribute { } class Sample { [Benchmark] public async Task Run() { await Task.Delay(10); } }");
}
