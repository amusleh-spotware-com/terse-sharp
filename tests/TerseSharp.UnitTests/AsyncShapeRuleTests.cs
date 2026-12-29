using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AsyncShapeRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.AsyncShape);

    [Theory]
    [InlineData("void Run(List<int> items) => items.ForEach(async item => await Task.Delay(item));", "gives an async lambda to Action<int>, which returns void", "write a foreach loop and await in its body")]
    [InlineData("void Run(int[] items) => Parallel.ForEach(items, async item => await Task.Delay(item));", "gives an async lambda to Action<int>, which returns void", "await Parallel.ForEachAsync with this body")]
    [InlineData("Action Run() => async () => await Task.Yield();", "gives an async lambda to Action, which returns void", "pass a delegate that returns Task, such as Func<Task>")]
    [InlineData("Action Run() => async delegate { await Task.Yield(); };", "gives an async lambda to Action, which returns void", "pass a delegate that returns Task, such as Func<Task>")]
    [InlineData("async Task Run() { await Task.Factory.StartNew(async () => await Task.Yield()); }", "waits only for the start of the async work given to StartNew", "use Task.Run, which waits for the async work itself")]
    [InlineData("Task Run() => Task.Factory.StartNew(async () => await Task.Yield());", "waits only for the start of the async work given to StartNew", "use Task.Run, which waits for the async work itself")]
    public void Findings_ForAnAsyncLambdaNobodyCanAwait_NamesTheDelegate(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("void Run(Task<Stream> open) { using var stream = open; }", "using disposes the task open, not its result", "await open")]
    [InlineData("void Run(Task<Stream> open) { using (var stream = open) { } }", "using disposes the task open, not its result", "await open")]
    [InlineData("void Run(Task<Stream> open) { using (open) { } }", "using disposes the task open, not its result", "await open")]
    [InlineData("Task<string> Run(string path) { using var reader = new StreamReader(path); return reader.ReadToEndAsync(); }", "returns the task of reader.ReadToEndAsync() and disposes reader before it ends", "make Run async and await reader.ReadToEndAsync()")]
    [InlineData("Task<string> Run(string path) { using (var reader = new StreamReader(path)) { return reader.ReadToEndAsync(); } }", "returns the task of reader.ReadToEndAsync() and disposes reader before it ends", "make Run async and await reader.ReadToEndAsync()")]
    [InlineData("Task Run() { using var limit = new CancellationTokenSource(100); return Task.Delay(50, limit.Token); }", "returns the task of Task.Delay(50, limit.Token) and disposes limit before it ends", "make Run async and await Task.Delay(50, limit.Token)")]
    public void Findings_ForAResourceThatEndsBeforeItsTask_NamesBoth(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("Task Run() { return null; }", "Run returns null instead of a task", "return Task.CompletedTask")]
    [InlineData("Task<string> Run() => null!;", "Run returns null instead of a task", "return Task.FromResult with a value of type string")]
    [InlineData("Func<Task> Run() => () => { return default; };", "the lambda returns null instead of a task", "return Task.CompletedTask")]
    [InlineData("async Task Run(Stream? stream) { await stream?.FlushAsync(); }", "awaits null when stream is null", "await (stream?.FlushAsync() ?? Task.CompletedTask)")]
    [InlineData("async Task Run(StreamReader? reader) { await reader?.ReadToEndAsync(); }", "awaits null when reader is null", "test reader for null first, then await")]
    [InlineData("void Run(Stream stream) { stream.FlushAsync(); }", "drops the task of stream.FlushAsync()", "return or await it, or write _ = stream.FlushAsync() when nothing waits for it")]
    [InlineData("void Run(Stream? stream) { stream?.FlushAsync(); }", "drops the task of stream?.FlushAsync()", "return or await it, or write _ = stream?.FlushAsync() when nothing waits for it")]
    [InlineData("Task Run() => new Task(() => { });", "creates a Task that does not start by itself", "call Task.Run with the same delegate")]
    [InlineData("TaskCompletionSource<int> Run() => new();", "TaskCompletionSource<int> runs its continuations inside the call that completes it", "new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously)")]
    [InlineData("TaskCompletionSource Run() => new TaskCompletionSource(TaskCreationOptions.LongRunning);", "TaskCompletionSource runs its continuations inside the call that completes it", "add TaskCreationOptions.RunContinuationsAsynchronously to the constructor arguments")]
    [InlineData("void Run(Stream stream) => stream.FlushAsync();", "drops the task of stream.FlushAsync()", "return or await it, or write _ = stream.FlushAsync() when nothing waits for it")]
    public void Findings_ForATaskThatIsNullDroppedOrCold_NamesTheReplacement(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("event EventHandler? Changed; void Run() => Changed += async (sender, change) => await Task.Yield();")]
    [InlineData("EventHandler Run() => async (sender, change) => await Task.Yield();")]
    [InlineData("event Action? Done; void Run() => Done += async () => await Task.Yield();")]
    [InlineData("Task Run() => Task.Run(async () => await Task.Yield());")]
    [InlineData("Task Run() => Task.Factory.StartNew(async () => await Task.Yield()).Unwrap();")]
    [InlineData("async Task Run() { await await Task.Factory.StartNew(async () => await Task.Yield()); }")]
    [InlineData("Task Run() => Task.Factory.StartNew(() => { });")]
    public void Findings_ForALambdaWithASignatureThatFits_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("async Task Run(Task<Stream> open) { using var stream = await open; }")]
    [InlineData("async Task<string> Run(string path) { using var reader = new StreamReader(path); return await reader.ReadToEndAsync(); }")]
    [InlineData("Task Run(Stream log) { using var scope = new MemoryStream(); return log.FlushAsync(); }")]
    [InlineData("Task<int> Run(string path) { using var reader = new StreamReader(path); return Task.FromResult(reader.Read()); }")]
    [InlineData("Task? Run() => null;")]
    [InlineData("ValueTask Run() => default;")]
    [InlineData("async Task<string?> Run() { await Task.Yield(); return null; }")]
    [InlineData("async Task Run(Stream? stream) { await (stream?.FlushAsync() ?? Task.CompletedTask); }")]
    [InlineData("void Run(Stream stream) { _ = stream.FlushAsync(); }")]
    [InlineData("void Run(Stream stream) { stream.Flush(); }")]
    [InlineData("void Run(Task work) { work.ContinueWith(done => Console.Error.WriteLine(done.Exception)); }")]
    [InlineData("void Run(Stream stream) { Received(stream).FlushAsync(); } static Stream Received(Stream stream) => stream;")]
    [InlineData("void Run(TaskScheduler scheduler) { var work = new Task(() => { }); work.Start(scheduler); }")]
    [InlineData("TaskCompletionSource<int> Run() => new(TaskCreationOptions.RunContinuationsAsynchronously);")]
    [InlineData("TaskCompletionSource<int> Run(TaskCreationOptions options) => new(options);")]
    [InlineData("List<Task> Run() => new List<Task>();")]
    [InlineData("void Run(Stream stream) => _ = stream.FlushAsync();")]
    [InlineData("Task Run(Stream stream) => stream.FlushAsync();")]
    [InlineData("Func<Task> Run(Stream stream) => () => stream.FlushAsync();")]
    public void Findings_ForATaskThatIsKept_IsSilent(string member) => AssertSilent(member);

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
    public void Findings_ForACheckThatHandsItsTaskBack_IsSilent() =>
        AssertSilent("void Run(Task work) { Checked(work); } static T Checked<T>(T value) => value;");
}
