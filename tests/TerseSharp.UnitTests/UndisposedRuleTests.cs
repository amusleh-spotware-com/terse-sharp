using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UndisposedRuleTests
{
    private const string Stubs = """
        using System;
        namespace Stub
        {
            public sealed class Job(int size) : IDisposable { public int Size => size; public void Dispose() { } }
            public sealed class Plain { }
            public sealed class Bag { public void Add(object item) { } }
            public static class BagExtensions { public static void KeepIn(this IDisposable item, Bag bag) => bag.Add(item); }
            public static class Native { public static void Take(IntPtr memory) { } }
            public static class Imaging { public static void Draw(IntPtr image) { } }
            public class Owner : IDisposable { protected int Count { get; set; } public void Dispose() => Dispose(true); protected virtual void Dispose(bool disposing) { Count++; } }
            public class Idle : IDisposable { public void Dispose() => Dispose(true); protected virtual void Dispose(bool disposing) { } }
        }
        namespace Microsoft.Win32 { public sealed class RegistryKey : IDisposable { public string Name => ""; public RegistryKey? OpenSubKey(string name) => null; public void Dispose() { } } }
        namespace System.Drawing { public sealed class Bitmap { public IntPtr GetHbitmap() => 1; } }
        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }
            public interface IServiceScope : IDisposable { IServiceProvider ServiceProvider { get; } }
            public static class ServiceProviderServiceExtensions { public static IServiceScope CreateScope(this IServiceProvider provider) => throw new NotSupportedException(); }
            public static class ServiceCollectionServiceExtensions { public static IServiceCollection AddSingleton<T>(this IServiceCollection services, T instance) where T : class => services; public static IServiceCollection AddSingleton<T>(this IServiceCollection services, Func<IServiceProvider, T> make) where T : class => services; }
        }
        """;

    private const string TwoFiles = "readonly FileStream first = File.OpenRead(\"a\"); readonly FileStream second = File.OpenRead(\"b\"); ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.Undisposed) { Others = [Stubs] };

    [Theory]
    [InlineData("string Read(string path) { var reader = new StreamReader(path); return reader.ReadToEnd(); }", "never disposes reader", "using var reader = new StreamReader(path)")]
    [InlineData("string Read() { var reader = new StreamReader(File.OpenRead(\"a\")); return reader.ReadToEnd(); }", "never disposes reader", "using var reader = new StreamReader(File.OpenRead(\"a\"))")]
    [InlineData("void Write(string path) { var file = File.Create(path); file.WriteByte(1); }", "never disposes file", "using var file = File.Create(path)")]
    [InlineData("async Task Run() { var stop = new CancellationTokenSource(1000); await Task.Delay(1, stop.Token); }", "never disposes stop", "using var stop = new CancellationTokenSource(1000)")]
    [InlineData("async Task Run() { var stop = new CancellationTokenSource(); stop.CancelAfter(9); await Task.Delay(1, stop.Token); }", "never disposes stop", "using var stop = new CancellationTokenSource()")]
    [InlineData("void Run() { var gate = new SemaphoreSlim(1); gate.AvailableWaitHandle.WaitOne(); }", "never disposes gate", "using var gate = new SemaphoreSlim(1)")]
    [InlineData("void Run(IServiceProvider services) { var scope = services.CreateScope(); scope.ServiceProvider.GetService(typeof(int)); }", "never disposes scope", "using var scope = services.CreateScope()")]
    [InlineData("string Read(string path) => new StreamReader(path).ReadToEnd();", "uses the StreamReader for one step of a chain and never disposes it", "using var held = new StreamReader(path)")]
    [InlineData("JsonElement Read(string text) => JsonDocument.Parse(text).RootElement;", "uses the JsonDocument for one step of a chain and never disposes it", "JsonElement.Parse(text)")]
    [InlineData("int Read(string text) => JsonDocument.Parse(text).RootElement.GetInt32();", "uses the JsonDocument for one step of a chain and never disposes it", "JsonElement.Parse(text)")]
    [InlineData("int Read(Stream stream) => JsonDocument.Parse(stream).RootElement.GetInt32();", "uses the JsonDocument for one step of a chain and never disposes it", "using var held = JsonDocument.Parse(stream)")]
    [InlineData("string? Read(RegistryKey key) { using var last = key.OpenSubKey(\"a\")?.OpenSubKey(\"b\"); return last?.Name; }", "uses the RegistryKey for one step of a chain and never disposes it", "using var held = key.OpenSubKey(\"a\")")]
    [InlineData("int Read(string path, bool skip) { var reader = new StreamReader(path); if (skip) return 0; var first = reader.Read(); reader.Dispose(); return first; }", "can leave before reader is disposed", "using var reader = new StreamReader(path)")]
    [InlineData("void Read(string path) { var reader = new StreamReader(path); if (reader.Read() < 0) throw new InvalidOperationException(); reader.Dispose(); }", "can leave before reader is disposed", "using var reader = new StreamReader(path)")]
    [InlineData("void Read(string[] paths) { foreach (var path in paths) { var reader = new StreamReader(path); if (reader.Read() < 0) continue; reader.Dispose(); } }", "can leave before reader is disposed", "using var reader = new StreamReader(path)")]
    public void Findings_ForALocalThatIsNotDisposed_OfferUsing(string member, string measured, string fix) => AssertFound(Class(member), measured, fix);

    [Theory]
    [InlineData("string Read(string path) { using var reader = new StreamReader(path); return reader.ReadToEnd(); }")]
    [InlineData("StreamReader Open(string path) { var reader = new StreamReader(path); reader.Read(); return reader; }")]
    [InlineData("void Open(string path, Bag bag) { var reader = new StreamReader(path); bag.Add(reader); }")]
    [InlineData("void Open(string path, Bag bag) { var reader = new StreamReader(path); reader.KeepIn(bag); }")]
    [InlineData("Action Open(string path) { var reader = new StreamReader(path); return () => reader.Dispose(); }")]
    [InlineData("void Run() { var work = new Task(() => { }); work.Start(); }")]
    [InlineData("byte[] Read() { var memory = new MemoryStream(); memory.WriteByte(1); return memory.ToArray(); }")]
    [InlineData("string? Read(string text) { var reader = new StringReader(text); return reader.ReadLine(); }")]
    [InlineData("void Run() { var gate = new SemaphoreSlim(1); gate.Wait(); }")]
    [InlineData("void Run() { var stop = new CancellationTokenSource(); stop.Cancel(); }")]
    [InlineData("CancellationToken Run() { var stop = new CancellationTokenSource(1000); return stop.Token; }")]
    [InlineData("string Read(Stream stream) { var reader = new StreamReader(stream); return reader.ReadToEnd(); }")]
    [InlineData("string Read(byte[] data) { var reader = new StreamReader(new MemoryStream(data)); return reader.ReadToEnd(); }")]
    [InlineData("void Read(string path) { var reader = new StreamReader(path); try { if (reader.Read() < 0) return; } finally { reader.Dispose(); } }")]
    [InlineData("void Read(RegistryKey key) { var sub = key.OpenSubKey(\"a\"); if (sub is null) return; Console.WriteLine(sub.Name); sub.Dispose(); }")]
    [InlineData("void Read(string path, bool skip) { var reader = new StreamReader(path); if (skip) { reader.Dispose(); return; } reader.Dispose(); }")]
    [InlineData("void Read(string path, int[] items) { var reader = new StreamReader(path); foreach (var item in items) { if (item < 0) continue; reader.Read(); } reader.Dispose(); }")]
    [InlineData("Task<string> Read(string path) { var reader = new StreamReader(path); return reader.ReadToEndAsync(); }")]
    [InlineData("JsonElement Read(string text) { var document = JsonDocument.Parse(text); return document.RootElement; }")]
    [InlineData("JsonElement Read(Stream stream) => JsonDocument.Parse(stream).RootElement;")]
    [InlineData("Stream Open(string path) { var reader = new StreamReader(path); var inner = reader.BaseStream; return inner; }")]
    [InlineData("Stream Open(string path) { var inner = new StreamReader(path).BaseStream; return inner; }")]
    [InlineData("void Run() { var buffer = new BufferedStream(null!); Console.WriteLine(buffer.CanRead); }")]
    [InlineData("static readonly JsonElement Empty = JsonDocument.Parse(\"{}\").RootElement;")]
    [InlineData("int Read(string text) => int.Parse(text).CompareTo(1);")]
    [InlineData("void Run() { var plain = new Plain(); Console.WriteLine(plain.GetHashCode()); }")]
    public void Findings_ForALocalThatEscapesOrNeedsNoEnd_AreEmpty(string member) => AssertSilent(Class(member));

    [Fact]
    public void Findings_ForALocalBeforeUsingDeclarations_OfferTheStatement()
    {
        var probe = Probe with { Language = LanguageVersion.CSharp7_3, Others = [] };

        var finding = Assert.Single(probe.Findings("using System.IO; class Sample { string Read(string path) { var reader = new StreamReader(path); return reader.ReadToEnd(); } }"));

        Assert.Equal("using (var reader = new StreamReader(path)) { ... }", finding.Fix);
    }

    [Theory]
    [InlineData("sealed class Sample : IDisposable { " + TwoFiles + "public void Dispose() => first.Dispose(); }", "Dispose never disposes second", "dispose second in Dispose")]
    [InlineData("sealed class Sample : IDisposable, IAsyncDisposable { " + TwoFiles + "public void Dispose() { first.Dispose(); second.Dispose(); } public async ValueTask DisposeAsync() { await first.DisposeAsync(); } }", "DisposeAsync leaves second open, which Dispose releases", "dispose second in DisposeAsync too")]
    [InlineData("sealed class Sample : IDisposable, IAsyncDisposable { " + TwoFiles + "public void Dispose() { first.Dispose(); GC.SuppressFinalize(this); } public async ValueTask DisposeAsync() { await first.DisposeAsync(); await second.DisposeAsync(); } }", "Dispose leaves second open, which DisposeAsync releases", "dispose second in Dispose too")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { reader?.Read(); reader = new StreamReader(path); } }", "replaces reader without disposing the old one", "call reader?.Dispose() first")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { reader = new StreamReader(path); } void Halt() { reader?.Read(); this.reader = null; } }", "clears reader without disposing it", "call reader?.Dispose() first")]
    [InlineData("sealed class Sample : Owner { protected override void Dispose(bool disposing) { Count = 0; } }", "the override of Dispose(bool) never calls its base", "end it with base.Dispose(disposing)")]
    public void Findings_ForAFieldOrATeardownThatLeavesSomethingOpen_NameIt(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("sealed class Sample : IDisposable { " + TwoFiles + "public void Dispose() { first.Dispose(); second?.Dispose(); } }")]
    [InlineData("sealed class Sample(Bag bag) : IDisposable { " + TwoFiles + "public void Dispose() { first.Dispose(); bag.Add(second); } }")]
    [InlineData("sealed class Sample : IDisposable { readonly Stream stream; Sample(Stream stream) { this.stream = stream; } public void Dispose() { } int Read() => stream.ReadByte(); }")]
    [InlineData("sealed class Sample : IDisposable { readonly MemoryStream stream = new(); public void Dispose() { } int Read() => stream.ReadByte(); }")]
    [InlineData("sealed class Sample : IDisposable { internal readonly FileStream stream = File.OpenRead(\"a\"); public void Dispose() { } }")]
    [InlineData("sealed class Sample { readonly FileStream stream = File.OpenRead(\"a\"); int Read() => stream.ReadByte(); }")]
    [InlineData("sealed class Sample : IDisposable, IAsyncDisposable { readonly FileStream stream = File.OpenRead(\"a\"); public void Dispose() => stream.Dispose(); public ValueTask DisposeAsync() { Dispose(); return default; } }")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { reader?.Dispose(); reader = new StreamReader(path); } }")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { reader = new StreamReader(path); } }")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { var old = reader; reader?.Read(); reader = new StreamReader(path); old?.Dispose(); } }")]
    [InlineData("sealed class Sample { StreamReader? reader; void Open(string path) { reader?.Read(); End(); reader = new StreamReader(path); } void End() => reader?.Dispose(); }")]
    [InlineData("sealed class Sample { CancellationTokenSource stop = new(); void Restart() { stop.Cancel(); stop = new CancellationTokenSource(); } }")]
    [InlineData("sealed class Sample : Owner { protected override void Dispose(bool disposing) { base.Dispose(disposing); } }")]
    [InlineData("sealed class Sample : Idle { protected override void Dispose(bool disposing) { Console.WriteLine(); } }")]
    [InlineData("sealed class Sample : StringReader { Sample() : base(\"a\") { } void Dispose(int count) { } }")]
    [InlineData("abstract class Sample : TextReader { protected override void Dispose(bool disposing) { Console.WriteLine(); } }")]
    public void Findings_ForAFieldThatIsReleasedOrNotOwned_AreEmpty(string source) => AssertSilent(source);

    [Theory]
    [InlineData("void Run() { var data = Marshal.AllocHGlobal(8); Marshal.WriteByte(data, 1); }", "allocates with Marshal.AllocHGlobal and never calls FreeHGlobal", "free it in a finally: Marshal.FreeHGlobal(data)")]
    [InlineData("unsafe void Run() { byte* data = (byte*)NativeMemory.Alloc(8); data[0] = 1; }", "allocates with NativeMemory.Alloc and never calls Free", "free it in a finally: NativeMemory.Free(data)")]
    [InlineData("GCHandle handle; void Run(byte[] data) { handle = GCHandle.Alloc(data, GCHandleType.Pinned); Console.WriteLine(handle.IsAllocated); }", "allocates with GCHandle.Alloc and never calls Free", "free it in a finally: handle.Free()")]
    [InlineData("void Run(Bitmap image) { var handle = image.GetHbitmap(); Imaging.Draw(handle); }", "allocates with image.GetHbitmap and never calls DeleteObject", "free it in a finally: DeleteObject(handle)")]
    [InlineData("void Run(IServiceCollection services) { services.AddSingleton(new Job(3)); }", "registers a Job the container never disposes", "services.AddSingleton(_ => new Job(3))")]
    [InlineData("void Run(string[] names) { ArrayPool<string>.Shared.Return(names); }", "returns an array that still holds its string references", "ArrayPool<string>.Shared.Return(names, clearArray: true)")]
    public void Findings_ForMemoryOrAnInstanceNobodyFrees_NameTheFree(string member, string measured, string fix) => AssertFound(Class(member), measured, fix);

    [Theory]
    [InlineData("void Run() { var data = Marshal.AllocHGlobal(8); try { Marshal.WriteByte(data, 1); } finally { Marshal.FreeHGlobal(data); } }")]
    [InlineData("IntPtr data; void Run() { data = Marshal.AllocHGlobal(8); } void End() => Marshal.FreeHGlobal(data);")]
    [InlineData("IntPtr Run() { var data = Marshal.AllocHGlobal(8); return data; }")]
    [InlineData("IntPtr Run() => Marshal.AllocHGlobal(8);")]
    [InlineData("void Run() { var data = Marshal.AllocHGlobal(8); Native.Take(data); }")]
    [InlineData("IntPtr Run(object item) { var handle = GCHandle.Alloc(item); return GCHandle.ToIntPtr(handle); }")]
    [InlineData("void Run(IServiceCollection services) { services.AddSingleton(new Plain()); }")]
    [InlineData("void Run(IServiceCollection services) { services.AddSingleton(_ => new Job(3)); }")]
    [InlineData("void Run(string[] names) { ArrayPool<string>.Shared.Return(names, clearArray: true); }")]
    [InlineData("void Run(string[] names) { Array.Clear(names); ArrayPool<string>.Shared.Return(names); }")]
    [InlineData("void Run(byte[] data) { ArrayPool<byte>.Shared.Return(data); }")]
    [InlineData("void Run<T>(T[] data) { ArrayPool<T>.Shared.Return(data); }")]
    public void Findings_ForMemoryThatIsFreedOrHandedOver_AreEmpty(string member) => AssertSilent(Class(member));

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

    private static string Class(string members) => "sealed class Sample { " + members + " }";

    private static string Source(string type) => $$"""
        using System;
        using System.Buffers;
        using System.Drawing;
        using System.IO;
        using System.Runtime.InteropServices;
        using System.Text.Json;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Win32;
        using Stub;

        {{type}}
        """;
}
