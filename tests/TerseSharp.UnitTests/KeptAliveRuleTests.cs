using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class KeptAliveRuleTests
{
    private const string Stubs = """
        using System;
        namespace Stub
        {
            public sealed class Feed { public event EventHandler? Changed; public static event EventHandler? Fired; public void Raise() => Changed?.Invoke(this, EventArgs.Empty); public static void Fire() => Fired?.Invoke(null, EventArgs.Empty); }
            public sealed class Subject : IObservable<int> { public IDisposable Subscribe(IObserver<int> observer) => throw new NotSupportedException(); }
            public class Raiser { public event EventHandler? Raised; public void Raise() => Raised?.Invoke(this, EventArgs.Empty); }
            public sealed class Job : IDisposable { public void Dispose() { } }
            public sealed class Plain { }
            public sealed class Shop : Microsoft.EntityFrameworkCore.DbContext { }
        }
        namespace Microsoft.EntityFrameworkCore { public class DbContext { } }
        namespace Microsoft.Extensions.Hosting { public interface IHostedService { } }
        namespace Microsoft.Extensions.Options { public interface IOptionsMonitor<T> { IDisposable? OnChange(Action<T, string?> listener); } }
        namespace Microsoft.Extensions.Primitives { public static class ChangeToken { public static IDisposable OnChange(Func<object> producer, Action consumer) => throw new NotSupportedException(); } }
        namespace Microsoft.Extensions.Caching.Memory
        {
            public interface IMemoryCache { }
            public static class CacheExtensions { public static T Set<T>(this IMemoryCache cache, object key, T value) => value; public static T Set<T>(this IMemoryCache cache, object key, T value, TimeSpan after) => value; }
        }
        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }
            public static class ServiceCollectionServiceExtensions { public static IServiceCollection AddTransient<T>(this IServiceCollection services) => services; public static IServiceCollection AddTransient<T, TImplementation>(this IServiceCollection services) => services; public static IServiceCollection AddScoped<T>(this IServiceCollection services) => services; }
        }
        """;

    private const string OnFired = " void OnFired(object? sender, EventArgs e) { } }";

    private const string OnChanged = " void OnChanged(object? sender, EventArgs e) { } }";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.KeptAlive) { Others = [Stubs] };

    [Theory]
    [InlineData("sealed class Sample(Feed feed) : IDisposable { public void Dispose() { feed.Changed += OnChanged; }" + OnChanged, "subscribes to feed.Changed inside Dispose", "feed.Changed -= OnChanged")]
    [InlineData("sealed class Sample(Feed feed) { void DetachFeed() { feed.Changed += OnChanged; }" + OnChanged, "subscribes to feed.Changed inside DetachFeed", "feed.Changed -= OnChanged")]
    [InlineData("sealed class Sample { void Start() { Feed.Fired += OnFired; }" + OnFired, "the static event Feed.Fired keeps this object alive, nothing removes the handler", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample { int count; void Start() { Feed.Fired += (_, _) => count++; } }", "the static event Feed.Fired keeps this object alive, nothing removes the handler", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample { void Start() { Feed.Fired += OnFired; } ~Sample() { Feed.Fired -= OnFired; }" + OnFired, "only the finalizer removes the handler of the static event Feed.Fired, and it cannot run while the event holds this object", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample : IDisposable { readonly Feed feed; Sample(Feed feed) { this.feed = feed ?? throw new ArgumentNullException(nameof(feed)); this.feed.Changed += OnChanged; } public void Dispose() { }" + OnChanged, "never removes its handler from this.feed.Changed, which can outlive this object", "in Dispose: this.feed.Changed -= OnChanged")]
    [InlineData("sealed class Sample { public Sample() => Feed.Fired += OnFired;" + OnFired, "the static event Feed.Fired keeps this object alive, nothing removes the handler", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample { void Start() => Feed.Fired += OnFired;" + OnFired, "the static event Feed.Fired keeps this object alive, nothing removes the handler", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample { Action Hook() => () => Feed.Fired += OnFired;" + OnFired, "the static event Feed.Fired keeps this object alive, nothing removes the handler", "in Dispose: Feed.Fired -= OnFired")]
    [InlineData("sealed class Sample(Feed feed) : IDisposable { public void Dispose() => feed.Changed += OnChanged;" + OnChanged, "subscribes to feed.Changed inside Dispose", "feed.Changed -= OnChanged")]
    public void Findings_ForAnEventThatKeepsTheSubscriber_NameTheRemoval(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("sealed class Sample : IDisposable { void Start() { Feed.Fired += OnFired; } public void Dispose() { Feed.Fired -= OnFired; }" + OnFired)]
    [InlineData("sealed class Sample { void Start() { Feed.Fired += OnFired; } static void OnFired(object? sender, EventArgs e) { } }")]
    [InlineData("sealed class Sample { void Start() { Feed.Fired += (_, _) => Console.WriteLine(new Exception { Source = \"a\" }); } }")]
    [InlineData("sealed class App { void Start() { Feed.Fired += OnFired; }" + OnFired)]
    [InlineData("sealed class Sample { static readonly Sample Instance = new(); Sample() { Feed.Fired += OnFired; }" + OnFired)]
    [InlineData("sealed class Sample { static event EventHandler? Own; void Start() { Sample.Own += OnFired; Own?.Invoke(this, EventArgs.Empty); }" + OnFired)]
    [InlineData("sealed class Sample : Raiser, IDisposable { void Start() { Raised += OnFired; } public void Dispose() { }" + OnFired)]
    [InlineData("sealed class Sample { void Start() { Console.CancelKeyPress += OnCancel; } void OnCancel(object? sender, ConsoleCancelEventArgs e) { } }")]
    [InlineData("sealed class Sample : IDisposable { readonly Feed feed = new(); void Start() { feed.Changed += OnChanged; } public void Dispose() { }" + OnChanged)]
    [InlineData("sealed class Sample(Feed feed) { void Start() { feed.Changed += OnChanged; }" + OnChanged)]
    [InlineData("sealed class Sample : IDisposable { void Start(Func<Feed> make) { make().Changed += OnChanged; } public void Dispose() { }" + OnChanged)]
    [InlineData("sealed class Sample { int count; void Start(int step) { count += step; } int Count() => count; }")]
    [InlineData("sealed class Sample : IDisposable { public Sample() => Feed.Fired += OnFired; public void Dispose() => Feed.Fired -= OnFired;" + OnFired)]
    [InlineData("sealed class Sample { int count; int Add(int step) => count += step; }")]
    public void Findings_ForAnEventThatEndsWithItsSubscriber_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData("sealed class Sample { void Run(CancellationToken token) { token.Register(() => { }); } }", "drops what token.Register returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = token.Register(...)")]
    [InlineData("sealed class Sample { async Task Run(CancellationToken token) { token.Register(() => { }); await Task.Delay(1, token); } }", "drops what token.Register returns, so nothing can end it", "keep it and dispose it: using var registration = token.Register(...)")]
    [InlineData("sealed class Sample(IObservable<int> source) { void Start(IObserver<int> sink) { source.Subscribe(sink); } }", "drops what source.Subscribe returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = source.Subscribe(...)")]
    [InlineData("sealed class Sample(IOptionsMonitor<string> options) { void Start() { _ = options.OnChange((_, _) => { }); } }", "drops what options.OnChange returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = options.OnChange(...)")]
    [InlineData("sealed class Sample { void Start() { ChangeToken.OnChange(() => this, () => { }); } }", "drops what ChangeToken.OnChange returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = ChangeToken.OnChange(...)")]
    [InlineData("sealed class Sample { void Watch(PropertyDescriptor property, object item) { property.AddValueChanged(item, OnFired); }" + OnFired, "adds a value-changed handler that nothing removes", "in Dispose: property.RemoveValueChanged(item, OnFired)")]
    [InlineData("sealed class Sample { async Task Run(CancellationToken token) { var both = CancellationTokenSource.CreateLinkedTokenSource(token); await Task.Delay(1, both.Token); } }", "never disposes the linked token source, which stays registered on its parent tokens", "using var both = CancellationTokenSource.CreateLinkedTokenSource(token)")]
    [InlineData("sealed class Sample { Task Run(CancellationToken token) => Task.Delay(1, CancellationTokenSource.CreateLinkedTokenSource(token).Token); }", "never disposes the linked token source, which stays registered on its parent tokens", "using var linked = CancellationTokenSource.CreateLinkedTokenSource(token)")]
    [InlineData("sealed class Sample { void Run(CancellationToken token) => token.Register(() => { }); }", "drops what token.Register returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = token.Register(...)")]
    [InlineData("sealed class Sample { void Run(CancellationToken token) => _ = token.Register(() => { }); }", "drops what token.Register returns, so nothing can end it", "keep it in a field and dispose it in Dispose: _registration = token.Register(...)")]
    public void Findings_ForARegistrationNothingEnds_NameWhatToKeep(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("sealed class Sample { void Run(CancellationToken token) { using var registration = token.Register(() => { }); } }")]
    [InlineData("sealed class Sample { void Run(Action<Action<CancellationToken>> run) => run(token => { token.Register(() => { }); }); }")]
    [InlineData("sealed class Sample { void Run() { using var own = new CancellationTokenSource(); own.Token.Register(() => { }); } }")]
    [InlineData("sealed class Sample : IHostedService { void Run(CancellationToken token) { token.Register(() => { }); } }")]
    [InlineData("sealed class Sample { readonly Subject subject = new(); void Start(IObserver<int> sink) { subject.Subscribe(sink); } }")]
    [InlineData("sealed class Sample { IDisposable Start(IObservable<int> source, IObserver<int> sink) => source.Subscribe(sink); }")]
    [InlineData("sealed class Sample { void Watch(PropertyDescriptor property, object item) { property.AddValueChanged(item, OnFired); property.RemoveValueChanged(item, OnFired); }" + OnFired)]
    [InlineData("sealed class Sample { async Task Run(CancellationToken token) { using var both = CancellationTokenSource.CreateLinkedTokenSource(token); await Task.Delay(1, both.Token); } }")]
    [InlineData("sealed class Sample { CancellationToken Run(CancellationToken token) { var both = CancellationTokenSource.CreateLinkedTokenSource(token); return both.Token; } }")]
    [InlineData("sealed class Sample { Task Run(CancellationToken token) { var both = CancellationTokenSource.CreateLinkedTokenSource(token); return Task.Delay(1, both.Token); } }")]
    [InlineData("sealed class Sample { async Task Run(CancellationToken token) { var both = CancellationTokenSource.CreateLinkedTokenSource(token); try { await Task.Delay(1, both.Token); } finally { both.Dispose(); } } }")]
    public void Findings_ForARegistrationThatEnds_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData("sealed class Sample { readonly Timer timer; Sample() { timer = new Timer(Tick, null, 0, 1000); } void Tick(object? state) { } }", "implement IDisposable and call timer.Dispose() there")]
    [InlineData("sealed class Sample : IDisposable { Timer? timer; int count; void Start() { timer = new Timer(_ => count++, null, 0, 1000); } public void Dispose() { } }", "call timer.Dispose() in Dispose")]
    [InlineData("sealed class Sample { readonly System.Timers.Timer timer = new(1000); void Start() { timer.Elapsed += OnElapsed; timer.Start(); } void OnElapsed(object? sender, System.Timers.ElapsedEventArgs e) { } }", "implement IDisposable and call timer.Dispose() there")]
    [InlineData("sealed class Sample { readonly PeriodicTimer timer = new(TimeSpan.FromSeconds(1)); async Task Run() { while (await timer.WaitForNextTickAsync()) { } } }", "implement IDisposable and call timer.Dispose() there")]
    public void Findings_ForATimerThatNeverStops_NameTheField(string source, string fix) =>
        AssertFound(source, "never disposes the timer timer, which keeps this object alive", fix);

    [Theory]
    [InlineData("sealed class Sample : IDisposable { readonly Timer timer; Sample() { timer = new Timer(Tick, null, 0, 1000); } public void Dispose() => timer.Dispose(); void Tick(object? state) { } }")]
    [InlineData("sealed class Sample { readonly Timer timer; Sample() { timer = new Timer(Tick, null, 1000, Timeout.Infinite); } void Tick(object? state) { } }")]
    [InlineData("sealed class Sample { readonly Timer timer; Sample() { timer = new Timer(Tick, null, 0, 1000); } static void Tick(object? state) { } }")]
    [InlineData("sealed class Sample { readonly Timer timer; Sample() { timer = new Timer(Tick, null, 0, 1000); } void Pause() => timer.Change(-1, -1); void Tick(object? state) { } }")]
    [InlineData("sealed class Sample { static Timer? timer; void Start() { timer = new Timer(Tick, null, 0, 1000); } void Tick(object? state) { } }")]
    [InlineData("sealed class Sample { readonly Timer timer; Sample(Timer timer) { this.timer = timer; } void Look() => Console.WriteLine(timer is null); }")]
    [InlineData("sealed class Sample { readonly System.Timers.Timer timer = new(1000) { AutoReset = false }; void Start() { timer.Elapsed += OnElapsed; timer.Start(); } void OnElapsed(object? sender, System.Timers.ElapsedEventArgs e) { } }")]
    [InlineData("sealed class Sample { readonly PeriodicTimer timer = new(TimeSpan.FromSeconds(1)); async Task Run(CancellationToken token) { while (await timer.WaitForNextTickAsync(token)) { } } }")]
    public void Findings_ForATimerThatStopsOrHoldsNothing_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData("sealed class Sample { void Count() { var meter = new Meter(\"a\"); meter.CreateCounter<int>(\"b\").Add(1); } }", "creates a Meter per call, and each one stays registered", "keep one: static readonly Meter Meter = new Meter(\"a\")")]
    [InlineData("sealed class Sample { void Trace() { new ActivitySource(\"a\").StartActivity(\"b\"); } }", "creates an ActivitySource per call, and each one stays registered", "keep one: static readonly ActivitySource Source = new ActivitySource(\"a\")")]
    [InlineData("sealed class Sample { void Save(Stream stream, object item) { new XmlSerializer(typeof(int), new XmlRootAttribute(\"a\")).Serialize(stream, item); } }", "loads a new assembly for this XmlSerializer on every call", "keep one: static readonly XmlSerializer Serializer = new XmlSerializer(typeof(int), new XmlRootAttribute(\"a\"))")]
    [InlineData("static class Sample { static readonly Shop Context = new(); }", "keeps the DbContext Context in a static field", "create one per operation with IDbContextFactory<Shop>, or inject a scoped Shop")]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static void Keep(string item) { Items.Add(item); } }", "the static Items only ever grows", "remove entries when they end, or cap its size")]
    [InlineData("static class Sample { static void Keep(IMemoryCache cache, string key, int value) { cache.Set(key, value); } }", "caches an entry that never expires", "cache.Set(key, value, TimeSpan.FromMinutes(5))")]
    [InlineData("static class Sample { static void Register(IServiceCollection services) { services.AddTransient<Job>(); } }", "registers the disposable Job as transient, so one resolved from the root provider lives until shutdown", "AddScoped<Job>(), or create it where it is used and dispose it there")]
    [InlineData("static class Sample { static void Register(IServiceCollection services) { services.AddTransient<IDisposable, Job>(); } }", "registers the disposable Job as transient, so one resolved from the root provider lives until shutdown", "AddScoped<IDisposable, Job>(), or create it where it is used and dispose it there")]
    public void Findings_ForAnObjectTheRuntimeKeeps_NameIt(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("sealed class Sample { static readonly Meter Meter = new(\"a\"); }")]
    [InlineData("sealed class Sample { void Count() { using var meter = new Meter(\"a\"); meter.CreateCounter<int>(\"b\").Add(1); } }")]
    [InlineData("sealed class Sample { readonly Meter meter; Sample() { meter = new Meter(\"a\"); } Meter Read() => meter; }")]
    [InlineData("sealed class Sample { void Save(Stream stream, object item) { new XmlSerializer(item.GetType()).Serialize(stream, item); } }")]
    [InlineData("sealed class Sample { void Save(Stream stream, object item) { new XmlSerializer(item.GetType(), \"space\").Serialize(stream, item); } }")]
    [InlineData("sealed class Sample { XmlSerializer Create(Type type) => new XmlSerializer(type, new XmlRootAttribute(\"a\")); }")]
    [InlineData("sealed class Sample { readonly Shop context = new(); Shop Read() => context; }")]
    [InlineData("static class Sample { static readonly Dictionary<Type, int> Items = new(); static void Keep(Type key) { Items[key] = 1; } }")]
    [InlineData("static class Sample { static readonly Dictionary<DayOfWeek, int> Items = new(); static void Keep(DayOfWeek key) { Items[key] = 1; } }")]
    [InlineData("static class Sample { static readonly Dictionary<string, int> Items = new(); static int Read(string key) { Items[key] = 1; return Items[key]; } }")]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static void Keep(string item) { Items.Add(item); } static void Drop(string item) { Items.Remove(item); } }")]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static Sample() { Items.Add(\"a\"); } static string Read() => Items[0]; }")]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static void Keep(string item) { if (Items.Count < 9) Items.Add(item); } }")]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static List<string> Keep(string item) { Items.Add(item); return Items; } }")]
    [InlineData("static class Sample { static void Keep(IMemoryCache cache, string key, int value) { cache.Set(key, value, TimeSpan.FromMinutes(1)); } }")]
    [InlineData("static class Sample { static void Register(IServiceCollection services) { services.AddTransient<Plain>(); services.AddScoped<Job>(); } }")]
    public void Findings_ForAnObjectThatIsSharedOrBounded_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData("sealed class Sample { void Run(CancellationToken token) { token.Register(() => { }); } }", PolicyAction.Warn)]
    [InlineData("static class Sample { static readonly List<string> Items = new(); static void Keep(string item) { Items.Add(item); } }", PolicyAction.Warn)]
    [InlineData("sealed class Sample { void Start() { Feed.Fired += OnFired; }" + OnFired, PolicyAction.Reject)]
    public void Findings_UnderReject_RefuseOnlyTheCertainShapes(string source, PolicyAction action)
    {
        var probe = Probe with { Policy = """{"policy":{"rules":{"keptAlive":{"action":"reject"}}}}""" };

        Assert.Equal(action, Assert.Single(probe.Findings(Source(source))).Action);
    }

    private static void AssertFound(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(Source(source)));

        var finding = Assert.Single(Probe.Findings(Source(source)));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(Source(source)));
        Assert.Empty(Probe.Findings(Source(source)));
    }

    private static string Source(string type) => $$"""
        using System;
        using System.Collections.Generic;
        using System.ComponentModel;
        using System.Diagnostics;
        using System.Diagnostics.Metrics;
        using System.IO;
        using System.Threading;
        using System.Threading.Tasks;
        using System.Xml.Serialization;
        using Microsoft.Extensions.Caching.Memory;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Hosting;
        using Microsoft.Extensions.Options;
        using Microsoft.Extensions.Primitives;
        using Stub;

        {{type}}
        """;
}
