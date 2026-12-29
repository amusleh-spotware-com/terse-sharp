using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PairedCallsRuleTests
{
    private const string Declarations = "public interface IFeed { Hub Hub { get; } event System.Action Ticked; int Count { get; set; } } public sealed class Hub { public void AddListener(object listener, bool unique = true) { } public void RemoveListener(object listener) { } public System.IDisposable Open(object listener) => null!; } ";

    [Theory]
    [InlineData("Watcher(IFeed feed) { feed.Hub.AddListener(this); }", "calls feed.Hub.AddListener(this) and no RemoveListener in this file undoes it", "write feed.Hub.RemoveListener(this) where this object ends, with the same receiver and argument")]
    [InlineData("Watcher(IFeed? feed) => feed?.Hub.AddListener(this);", "calls feed?.Hub.AddListener(this) and no RemoveListener in this file undoes it", "write feed.Hub.RemoveListener(this) where this object ends, with the same receiver and argument")]
    [InlineData("IFeed feed; Watcher(IFeed other) { feed = other; feed.Hub.AddListener(this); } void Stop(IFeed other) => other.Hub.RemoveListener(this);", "calls feed.Hub.AddListener(this) and no RemoveListener in this file undoes it", "write feed.Hub.RemoveListener(this) where this object ends, with the same receiver and argument")]
    [InlineData("Watcher(IFeed feed) { feed.Ticked += Run; } void Run() { }", "adds a handler with feed.Ticked += Run and nothing in this file removes it", "write feed.Ticked -= Run where this object ends")]
    public void Findings_ForAnOpeningCallNothingCloses_NameTheMissingCall(string members, string measured, string fix)
    {
        var finding = Assert.Single(Probe().Findings(Class(members)));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("IFeed feed; Watcher(IFeed other) { feed = other; feed.Hub.AddListener(this); } void Stop() => feed.Hub.RemoveListener(this);")]
    [InlineData("IFeed? feed; Watcher(IFeed other) { feed = other; feed.Hub.AddListener(this, unique: false); } void Stop() => feed?.Hub.RemoveListener(this);")]
    [InlineData("IFeed feed; Watcher(IFeed other) { feed = other; feed.Ticked += Run; } void Stop() => feed.Ticked -= Run; void Run() { }")]
    [InlineData("void Changed(IFeed? oldFeed, IFeed newFeed) { oldFeed?.Hub.RemoveListener(this); newFeed.Hub.AddListener(this); if (oldFeed is not null) oldFeed.Ticked -= Run; newFeed.Ticked += Run; } void Run() { }")]
    [InlineData("IFeed? feed; Watcher(IFeed other) { feed = other; feed.Ticked += Run; } void Stop() => feed?.Ticked -= Run; void Run() { }")]
    [InlineData("IFeed feed; Watcher(IFeed feed) { this.feed = feed; this.feed.Ticked += this.Run; this.feed.Hub.AddListener(this); } void Stop() { feed.Ticked -= Run; feed.Hub.RemoveListener(this); } void Run() { }")]
    [InlineData("IFeed held; Watcher(IFeed feed) { held = feed ?? throw new System.ArgumentNullException(); feed.Ticked += Run; feed.Hub.AddListener(this); } void Stop() { held.Ticked -= Run; held.Hub.RemoveListener(this); } void Run() { }")]
    [InlineData("IFeed feed = null!; Watcher() { var hub = feed.Hub; hub.AddListener(this); } void Stop() => feed.Hub.RemoveListener(this);")]
    [InlineData("Watcher(IFeed feed) { feed.Count += 1; var step = feed; step.Count += feed.Count; }")]
    [InlineData("Watcher(IFeed feed) { feed.Ticked += () => { }; }")]
    [InlineData("void AddListener(object listener) { } Watcher() { AddListener(this); }")]
    public void Findings_ForAClosedPairOrAnotherShape_AreNone(string members)
    {
        var probe = Probe();

        Assert.Empty(probe.Errors(Class(members)));
        Assert.Empty(probe.Measured(Class(members)));
    }

    [Theory]
    [InlineData("src/Shop/Watcher.cs", 1)]
    [InlineData("src/Shop/Legacy/Watcher.cs", 0)]
    [InlineData("tests/Watcher.cs", 0)]
    public void Findings_ForAConventionWithPaths_FollowThem(string path, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.PairedCalls) { Path = path, Policy = """{"policy":{"rules":{"pairedCalls":{"pairs":"AddListener -> RemoveListener","paths":["src/"],"except":["src/Shop/Legacy/"]}}}}""" };

        Assert.Equal(count, probe.Measured(Class("Watcher(IFeed feed) { feed.Hub.AddListener(this); }")).Length);
    }

    [Theory]
    [InlineData("async System.Threading.Tasks.Task Start(Hub hub) { await hub.JoinAsync(this); }", 1)]
    [InlineData("async System.Threading.Tasks.Task Start(Hub hub) { await hub.JoinAsync(this).ConfigureAwait(false); }", 1)]
    [InlineData("void Start(Hub hub) { _ = hub.JoinAsync(this); }", 1)]
    [InlineData("async System.Threading.Tasks.Task Start(Hub hub) { await hub.JoinAsync(this); } void Stop(Hub hub) => hub.Leave(this);", 0)]
    [InlineData("async System.Threading.Tasks.Task Start(Hub hub) { await hub.JoinAsync(this); } void Stop(Hub hub) => hub.Drop(this);", 0)]
    [InlineData("System.Threading.Tasks.Task held = null!; void Start(Hub hub) { held = hub.JoinAsync(this); }", 0)]
    public void Findings_ForAnAwaitedOpeningWithTwoClosings_AcceptEitherOne(string members, int count)
    {
        const string Hub = "public sealed class Hub { public System.Threading.Tasks.Task JoinAsync(object listener) => null!; public void Leave(object listener) { } public void Drop(object listener) { } } ";
        var probe = new CodeRuleProbe(PolicyRule.PairedCalls) { Policy = """{"policy":{"rules":{"pairedCalls":{"pairs":["JoinAsync -> Leave","JoinAsync -> Drop"]}}}}""" };
        var source = Hub + "public sealed class Watcher { " + members + " }";

        Assert.Empty(probe.Errors(source));
        Assert.Equal(Enumerable.Repeat("calls hub.JoinAsync(this) and no Leave or Drop in this file undoes it", count), probe.Measured(source));
    }

    [Fact]
    public void Findings_WithoutAPair_AreNone() =>
        Assert.Empty(new CodeRuleProbe(PolicyRule.PairedCalls).Measured(Class("Watcher(IFeed feed) { feed.Hub.AddListener(this); feed.Ticked += Run; } void Run() { }")));

    private static CodeRuleProbe Probe() => new(PolicyRule.PairedCalls) { Policy = """{"policy":{"rules":{"pairedCalls":{"pairs":["AddListener -> RemoveListener","+= -> -="]}}}}""" };

    private static string Class(string members) => Declarations + "public sealed class Watcher { " + members + " }";
}
