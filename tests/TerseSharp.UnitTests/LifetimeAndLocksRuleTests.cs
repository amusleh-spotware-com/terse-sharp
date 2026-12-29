using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class LifetimeAndLocksRuleTests
{
    private const string LockFix = "lock a private field: private readonly System.Threading.Lock gate = new()";

    private const string NotInFinally = "gate.Release() is not in a finally, so an exception keeps the lock taken";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.LifetimeAndLocks);

    [Theory]
    [InlineData("async Task<string> Load(string url) { using var client = new HttpClient(); return await client.GetStringAsync(url); }")]
    [InlineData("async Task<string> Load(string url) { HttpClient client = new(); return await client.GetStringAsync(url); }")]
    [InlineData("Task<string> Load(string url) => new HttpClient().GetStringAsync(url);")]
    [InlineData("async Task Load() { using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(1) }) { await client.GetStringAsync(\"a\"); } }")]
    public void Findings_ForAnHttpClientPerCall_OfferASharedOne(string member)
    {
        var finding = Assert.Single(Found(member));

        Assert.Equal("creates an HttpClient on every call", finding.Measured);
        Assert.Equal("share one, set up like this one: static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })", finding.Fix);
    }

    [Fact]
    public void Findings_ForAnHttpClientOverItsOwnHandler_KeepTheHandlerSettings()
    {
        var finding = Assert.Single(Found("void Load() { using var handler = new SocketsHttpHandler { AllowAutoRedirect = false }; using var client = new HttpClient(handler); }"));

        Assert.Equal("share one client over one handler in static readonly fields, and keep the settings of handler", finding.Fix);
    }

    [Fact]
    public void Findings_ForAnHttpClientInATopLevelProgram_AreEmpty() =>
        Assert.Empty(Probe.Findings("using System.Net.Http; Load(); void Load() { using var client = new HttpClient(); }"));

    [Fact]
    public void Findings_ForAnHttpClientWhereTheFactoryIsReferenced_OfferTheFactory()
    {
        var probe = Probe with { Others = ["namespace System.Net.Http; public interface IHttpClientFactory { HttpClient CreateClient(string name); }"] };

        var finding = Assert.Single(probe.Findings(Class("void Load() { using var client = new HttpClient(); }")));

        Assert.Equal("take IHttpClientFactory and call CreateClient(), which reuses the connections", finding.Fix);
    }

    [Theory]
    [InlineData("static readonly HttpClient Shared = new();")]
    [InlineData("HttpClient Create() => new HttpClient();")]
    [InlineData("static async Task Main() { using var client = new HttpClient(); await client.GetStringAsync(\"a\"); }")]
    [InlineData("void Load() { using var client = new HttpClient(new HttpClientHandler(), disposeHandler: false); }")]
    [InlineData("void Load(HttpMessageHandler handler) { using var client = new HttpClient(handler); }")]
    [InlineData("HttpClient client = null!; void Open() { client = new HttpClient(); }")]
    [InlineData("void Load(string[] urls) { var client = new HttpClient(); Parallel.ForEach(urls, url => client.GetStringAsync(url)); }")]
    [InlineData("void Register(Action<Func<HttpClient>> add) => add(() => new HttpClient());")]
    public void Findings_ForAnHttpClientThatIsSharedLentOrHandedOut_AreEmpty(string member) => Assert.Empty(Found(member));

    [Fact]
    public void Judge_ForAnHttpClientInATestProject_IsSilent()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var root = CSharpSyntaxTree.ParseText(Class("void Load() { using var client = new HttpClient(); }"), cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        var created = root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Single();
        var production = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);

        Assert.NotEmpty(HttpClientPerCall.Rules[0].Judge(created, production));
        Assert.Empty(HttpClientPerCall.Rules[0].Judge(created, production with { Project = project }));
    }

    [Theory]
    [InlineData("void Start() { new Timer(_ => { }, null, 0, 1000); }", "drops the Timer it creates, so the collector stops it")]
    [InlineData("void Start() { _ = new Timer(_ => { }, null, 0, 1000); }", "drops the Timer it creates, so the collector stops it")]
    [InlineData("void Start() { var timer = new Timer(_ => { }, null, 0, 1000); }", "never uses the Timer timer again, so the collector stops it")]
    public void Findings_ForATimerNothingKeeps_NameIt(string member, string measured)
    {
        var finding = Assert.Single(Found(member));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal("keep it in a field and dispose it with its owner: _timer = new Timer(_ => { }, null, 0, 1000)", finding.Fix);
    }

    [Theory]
    [InlineData("Timer? timer; void Start() { timer = new Timer(_ => { }, null, 0, 1000); }")]
    [InlineData("void Start() { using var timer = new Timer(_ => { }, null, 0, 1000); Thread.Yield(); }")]
    [InlineData("void Start() { var timer = new Timer(_ => { }, null, 0, 1000); GC.KeepAlive(timer); }")]
    [InlineData("void Start() { new Timer(_ => { }); }")]
    [InlineData("void Start() { new Other.Timer(1, 2); }")]
    public void Findings_ForATimerThatIsKeptOrNeverStarted_AreEmpty(string member)
    {
        var probe = Probe with { Others = ["namespace Other; public sealed class Timer(int first, int second) { public int Sum => first + second; }"] };

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Empty(probe.Findings(Class(member)));
    }

    [Theory]
    [InlineData("void Run() { lock (this) { } }", "locks on this, which any caller can lock too")]
    [InlineData("void Run() { lock (typeof(Sample)) { } }", "locks on typeof(Sample), which the whole process can lock")]
    [InlineData("void Run() { lock (new object()) { } }", "locks on a new object, so no thread ever waits")]
    [InlineData("void Run(string name) { lock (name) { } }", "locks on the string name, which interning shares")]
    [InlineData("void Run() { var gate = new object(); lock (gate) { } }", "locks on the local gate, which no other thread sees")]
    public void Findings_ForALockThatDoesNotLock_NameTheTarget(string member, string measured)
    {
        var finding = Assert.Single(Found(member));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(LockFix, finding.Fix);
    }

    [Fact]
    public void Findings_ForALockBeforeTheLockType_OfferAnObject()
    {
        var probe = Probe with { Language = LanguageVersion.CSharp12 };

        Assert.Equal("lock a private field: private readonly object gate = new object()", Assert.Single(probe.Findings(Class("void Run() { lock (this) { } }"))).Fix);
    }

    [Fact]
    public void Findings_ForALockOnASemaphore_OfferItsOwnRelease()
    {
        var finding = Assert.Single(Found("readonly SemaphoreSlim gate = new(1); void Run() { lock (gate) { } }"));

        Assert.Equal("locks on the SemaphoreSlim gate, which Wait and Release ignore", finding.Measured);
        Assert.Equal("gate.Wait(); try { ... } finally { gate.Release(); }", finding.Fix);
    }

    [Theory]
    [InlineData("readonly Lock gate = new(); void Run() { lock (gate) { } }")]
    [InlineData("void Run(object shared) { var gate = shared; lock (gate) { } }")]
    [InlineData("void Run() { var gate = new object(); Parallel.For(0, 9, _ => { lock (gate) { } }); }")]
    [InlineData("void Run(List<object> items) { var item = new object(); items.Add(item); lock (item) { } }")]
    public void Findings_ForALockOthersCanWaitOn_AreEmpty(string member) => Assert.Empty(Found(member));

    [Theory]
    [InlineData("void Run() { gate.Wait(); Work(); gate.Release(); }", NotInFinally, "gate.Wait(); try { ... } finally { gate.Release(); }")]
    [InlineData("async Task Run() { await gate.WaitAsync(); Work(); gate.Release(); }", NotInFinally, "await gate.WaitAsync(); try { ... } finally { gate.Release(); }")]
    [InlineData("void Run() { Monitor.Enter(sync); Work(); Monitor.Exit(sync); }", "Monitor.Exit(sync) is not in a finally, so an exception keeps the lock taken", "lock (sync) { ... }")]
    public void Findings_ForAReleaseOutsideFinally_WrapTheWork(string member, string measured, string fix)
    {
        var finding = Assert.Single(Found(Gated(member)));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("void Run() { gate.Wait(); try { Work(); } finally { gate.Release(); } }")]
    [InlineData("void Run() { Monitor.Enter(sync); try { Work(); } finally { Monitor.Exit(sync); } }")]
    [InlineData("void Run() { gate.Wait(); try { Work(); gate.Release(); } catch { gate.Release(); throw; } }")]
    [InlineData("void Run() { gate.Wait(); Work(); }")]
    [InlineData("void Run() { gate.Wait(); Work(); next.Release(); }")]
    [InlineData("void Run() { gate.Release(); Work(); gate.Wait(); }")]
    [InlineData("void Run() { gate.Wait(); gate.Release(); }")]
    [InlineData("void Run(Task task) { task.Wait(); Work(); }")]
    public void Findings_ForAReleaseThatAlwaysRunsOrIsASignal_AreEmpty(string member) => Assert.Empty(Found(Gated(member)));

    [Theory]
    [InlineData("readonly SpinLock gate = new(true);", "the readonly SpinLock gate is copied on every call, so it never locks", "drop readonly")]
    [InlineData("[ThreadStatic] int count;", "[ThreadStatic] does nothing on the instance field count", "make it static, or use ThreadLocal<int>")]
    [InlineData("[ThreadStatic] static int count = 5;", "the initializer of [ThreadStatic] count runs on the first thread only", "use ThreadLocal<int>(() => 5)")]
    [InlineData("private readonly object gate = new(); void Run() { lock (gate) { } }", "the object gate is used only in lock", "private readonly System.Threading.Lock gate = new()")]
    public void Findings_ForAFieldThatCannotDoItsJob_NameIt(string member, string measured, string fix)
    {
        var finding = Assert.Single(Found(member));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("SpinLock gate = new(true);")]
    [InlineData("[ThreadStatic] static int count;")]
    [InlineData("[ThreadStatic] static int count = 0;")]
    [InlineData("internal readonly object gate = new(); void Run() { lock (gate) { } }")]
    [InlineData("readonly object gate = new(); void Run() { lock (gate) { Monitor.Pulse(gate); } }")]
    [InlineData("readonly object gate = new(); IEnumerable<int> Run() { lock (gate) { yield return 1; } }")]
    [InlineData("readonly object gate = new();")]
    public void Findings_ForAFieldThatWorks_AreEmpty(string member) => Assert.Empty(Found(member));

    [Fact]
    public void Findings_ForAnObjectGateBeforeTheLockType_AreEmpty() =>
        Assert.Empty((Probe with { Language = LanguageVersion.CSharp12 }).Findings(Class("readonly object gate = new(); void Run() { lock (gate) { } }")));

    [Fact]
    public void Findings_ForAnObjectGateUnderReject_OnlyWarn()
    {
        var probe = Probe with { Policy = """{"policy":{"rules":{"lifetimeAndLocks":"reject"}}}""" };

        Assert.Equal(PolicyAction.Warn, Assert.Single(probe.Findings(Class("readonly object gate = new(); void Run() { lock (gate) { } }"))).Action);
        Assert.Equal(PolicyAction.Reject, Assert.Single(probe.Findings(Class("void Run() { lock (this) { } }"))).Action);
    }

    private static IReadOnlyList<PolicyFinding> Found(string members)
    {
        Assert.Empty(Probe.Errors(Class(members)));

        return Probe.Findings(Class(members));
    }

    private static string Gated(string member) =>
        "readonly SemaphoreSlim gate = new(1); readonly SemaphoreSlim next = new(0); readonly object sync = new(); static void Work() { } " + member;

    private static string Class(string members) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Net.Http;
        using System.Threading;
        using System.Threading.Tasks;

        sealed class Sample
        {
            {{members}}
        }
        """;
}
