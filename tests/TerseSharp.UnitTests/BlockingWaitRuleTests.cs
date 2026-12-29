using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class BlockingWaitRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.BlockingWait);

    [Theory]
    [InlineData("int Run(Task<int> work) => work.Result;", "blocks on work.Result", "make Run async and await work")]
    [InlineData("int? Run(Task<int>? work) => work?.Result;", "blocks on work.Result", "make Run async and await work")]
    [InlineData("void Run(Task work) => work.Wait();", "blocks on work.Wait()", "make Run async and await work")]
    [InlineData("void Run(Task work) => work.Wait(1000);", "blocks on work.Wait(1000)", "make Run async and await work.WaitAsync with the same limit")]
    [InlineData("void Run(Task a, Task b) => Task.WaitAll(a, b);", "blocks on Task.WaitAll(a, b)", "make Run async and await Task.WhenAll with the same tasks")]
    [InlineData("void Run(Task a) { Task.WaitAny(a); }", "blocks on Task.WaitAny(a)", "make Run async and await Task.WhenAny with the same tasks")]
    [InlineData("int Run(ValueTask<int> work) => work.GetAwaiter().GetResult();", "blocks on work.GetAwaiter().GetResult()", "make Run async and await work")]
    [InlineData("void Run(Task work) => work.ConfigureAwait(false).GetAwaiter().GetResult();", "blocks on work.ConfigureAwait(false).GetAwaiter().GetResult()", "make Run async and await work")]
    [InlineData("Func<int> Run(Task<int> work) => () => work.Result;", "blocks on work.Result", "move the call to an async method and await work")]
    [InlineData("async Task Run(Task<int> work) { await Task.Yield(); _ = work.Result; }", "blocks on work.Result", "await work")]
    [InlineData("async Task<int> Run(bool ready, Task<int> work) { if (ready) { await work; } return work.Result; }", "blocks on work.Result", "await work")]
    public void Findings_ForABlockedTask_NamesItAndTheAwait(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("async Task Run() { Thread.Sleep(100); await Task.Yield(); }", "blocks on Thread.Sleep(100)", "await Task.Delay(100)")]
    [InlineData("async Task Run(SemaphoreSlim gate) { gate.Wait(); await Task.Yield(); }", "calls gate.Wait() synchronously in an async method", "await gate.WaitAsync()")]
    [InlineData("async Task Run(Stream stream) { stream.Flush(); await Task.Yield(); }", "calls stream.Flush() synchronously in an async method", "await stream.FlushAsync()")]
    [InlineData("async Task<string> Run(string path) { await Task.Yield(); return File.ReadAllText(path); }", "calls File.ReadAllText(path) synchronously in an async method", "await File.ReadAllTextAsync(path)")]
    [InlineData("async Task Run() { Load(); await Task.Yield(); } void Load() { } Task LoadAsync() => Task.CompletedTask;", "calls Load() synchronously in an async method", "await LoadAsync()")]
    public void Findings_ForASynchronousCallInAnAsyncBody_NamesTheAsyncForm(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("async Task<int> Run(Task<int> work) { await work; return work.Result; }")]
    [InlineData("async Task<int> Run(Task<int> work) { await work.ConfigureAwait(false); return work.Result; }")]
    [InlineData("async Task<int> Run(Task<int> work) { try { await work; } finally { } return work.Result; }")]
    [InlineData("async Task<int> Run(Task<int> a, Task<int> b) { await Task.WhenAll(a, b); return a.Result + b.Result; }")]
    [InlineData("async Task<int> Run(Task<int> a, Task<int> b) { var all = Task.WhenAll(a, b); await all; return a.Result; }")]
    [InlineData("async Task<int[]> Run(List<Task<int>> tasks) { await Task.WhenAll(tasks); return tasks.Select(done => done.Result).ToArray(); }")]
    [InlineData("async Task<int> Run(List<Task<int>> tasks) { await Task.WhenAll(tasks); var sum = 0; foreach (var done in tasks) sum += done.Result; return sum; }")]
    [InlineData("async Task<int> Run(Task<int>[] tasks) { await Task.WhenAll(tasks); return tasks[0].Result; }")]
    [InlineData("async Task<int> Run(Task<int> a, Task<int> b) { var first = await Task.WhenAny(a, b); return first.Result; }")]
    [InlineData("async Task<int> Run(Task<int>[] tasks) { var sum = 0; await foreach (var done in Task.WhenEach(tasks)) sum += done.Result; return sum; }")]
    [InlineData("ValueTask<int> Run(ValueTask<int> work) => work.IsCompletedSuccessfully ? new ValueTask<int>(work.Result) : work;")]
    [InlineData("int Run(Task<int> work) => work is { IsCompletedSuccessfully: true } ? work.Result : 0;")]
    [InlineData("Task<int> Run(Task<int> work) => work.ContinueWith(done => done.Result + 1);")]
    [InlineData("Task<int> Run(Task<int> work) => work.ContinueWith(Next); int Next(Task<int> done) => done.Result;")]
    public void Findings_ForATaskKnownToBeComplete_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("async Task Run(MemoryStream buffer) { buffer.Flush(); await Task.Yield(); }")]
    [InlineData("async Task Run(Stream stream) { stream.Dispose(); await Task.Yield(); }")]
    [InlineData("async Task Run(System.Xml.XmlWriter writer) { writer.Flush(); await Task.Yield(); }")]
    [InlineData("async Task LoadAsync() { Load(); await Task.Yield(); } void Load() { }")]
    [InlineData("void Run(SemaphoreSlim gate) { gate.Wait(); Thread.Sleep(10); }")]
    [InlineData("async Task<bool> Run(SemaphoreSlim gate) { await Task.Yield(); return gate.Wait(0); }")]
    [InlineData("async Task Run(Stream stream) { await Task.Yield(); lock (this) { stream.Flush(); } }")]
    [InlineData("async Task Run(Stream stream) { await Task.Yield(); Action flush = () => stream.Flush(); flush(); }")]
    [InlineData("async Task Run() { Load(1); await Task.Yield(); } void Load(int id) { } Task LoadAsync(string name) => Task.CompletedTask;")]
    [InlineData("int Run(Reply reply) => reply.Result; sealed record Reply(int Result);")]
    [InlineData("string Run(Task<int> work) => nameof(work.Result);")]
    [InlineData("System.Linq.Expressions.Expression<Func<Task<int>, int>> Run() => work => work.Result;")]
    [InlineData("int GetResult(Task<int> work) => work.GetAwaiter().GetResult();")]
    public void Findings_ForAnInnocentLookAlike_IsSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForAddOnAnEntityFrameworkContext_IsSilent()
    {
        var probe = Probe with
        {
            Others = ["namespace Microsoft.EntityFrameworkCore { public class DbContext { public void Add(object entity) { } public System.Threading.Tasks.Task AddAsync(object entity) => System.Threading.Tasks.Task.CompletedTask; } }"],
        };
        var source = Class("async Task Run(Microsoft.EntityFrameworkCore.DbContext context) { context.Add(this); await Task.Yield(); }");

        Assert.Empty(probe.Errors(source));
        Assert.Empty(probe.Measured(source));
    }

    private static void AssertFound(string member, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(Class(member)));

        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks; class Sample { " + member + " }";

    [Fact]
    public void Findings_ForAWaitOnAnotherTask_StillNamesTheSecondOne() => Assert.Equal(
        ["blocks on Task.WaitAll(a)", "blocks on b.Result"],
        Probe.Measured(Class("int Run(Task a, Task<int> b) { Task.WaitAll(a); return b.Result; }")));

    [Theory]
    [InlineData("public void Dispose() => Stop().Wait(); Task Stop() => Task.CompletedTask;", "blocks on Stop().Wait()", "implement IAsyncDisposable and await Stop() in DisposeAsync")]
    [InlineData("public override string ToString() => Load().Result; Task<string> Load() => Task.FromResult(string.Empty);", "blocks on Load().Result", "await Load() in an async caller, ToString cannot become async")]
    [InlineData("sealed class Job : IComparable<int> { public int CompareTo(int other) => Load(other).Result; static Task<int> Load(int id) => Task.FromResult(id); }", "blocks on Load(other).Result", "await Load(other) in an async caller, CompareTo cannot become async")]
    [InlineData("void Run(Task a, Task b) { Task.WaitAll([a, b], 1000); }", "blocks on Task.WaitAll([a, b], 1000)", "make Run async and await Task.WhenAll with the same tasks and limit")]
    [InlineData("void Run(Job? job) => job?.Stop().GetAwaiter().GetResult(); sealed class Job { public Task Stop() => Task.CompletedTask; }", "blocks on job.Stop().GetAwaiter().GetResult()", "make Run async and await job.Stop()")]
    [InlineData("async Task Run(CancellationToken stop) { Load(1); await Task.Yield(); } void Load(int id) { } Task LoadAsync(int id, CancellationToken stop) => Task.CompletedTask;", "calls Load(1) synchronously in an async method", "await LoadAsync(1, stop)")]
    [InlineData("async Task Run(CancellationToken stop) { Load(1); await Task.Yield(); } void Load(params int[] ids) { } Task LoadAsync(int[] ids, CancellationToken stop) => Task.CompletedTask; Task LoadAsync(params int[] ids) => Task.CompletedTask;", "calls Load(1) synchronously in an async method", "await LoadAsync(1)")]
    [InlineData("int Run(bool left, Task<int> a, Task<int> b) { Task.WaitAll(a, b); return (left ? a : b).Result; }", "blocks on Task.WaitAll(a, b)", "make Run async and await Task.WhenAll with the same tasks")]
    public void Findings_ForAMemberThatCannotSimplyBecomeAsync_NamesAFixThatCompiles(string member, string measured, string fix) => AssertFound(member, measured, fix);
}
