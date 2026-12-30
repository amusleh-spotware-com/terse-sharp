using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.UnitTests;

internal sealed class LayeredSolution : IDisposable
{
    private const string Generator = """
        using Microsoft.CodeAnalysis;
        [Generator]
        public sealed class Layers : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) =>
            {
                if (compilation.AssemblyName is not "Infra") { output.AddSource("Quiet.g.cs", "namespace " + compilation.AssemblyName + "; internal static class Emitted { public static void Quietly() { } }"); return; }
                output.AddSource("Parts.g.cs", "namespace Infra; public partial class Special { public Special(string text) : base(9) { } } public partial class Late { public void Dispatch() { } } public partial class Model { public int Amount { get => _amount; set => _amount = value; } public void Submit(int extra) { Refresh(); } ~Model() { } }");
                output.AddSource("Alias.g.cs", "global using Orders = Contracts.OrderBase; global using MarkedAttribute = Contracts.MarkAttribute;");
                output.AddSource("Types.g.cs", "namespace Infra; public class GenStore : Contracts.IStore { public void Save(int id) { new SqlStore().Save(id); } public string Name => string.Empty; public event System.Action Changed; } public class Report : Contracts.OrderBase { public Report() : base(1) { } public override void Ship() { base.Ship(); } } public class Quick : System.IDisposable { void System.IDisposable.Dispose() { } }");
            });
        }
        """;

    private static readonly (string Path, string Text)[] Files =
    [
        ("Directory.Build.props", "<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework><LangVersion>preview</LangVersion><Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings></PropertyGroup></Project>"),
        ("Layered.slnx", "<Solution><Project Path=\"Contracts/Contracts.csproj\" /><Project Path=\"Infra/Infra.csproj\" /><Project Path=\"Web/Web.csproj\" /><Project Path=\"Other/Other.csproj\" /><Project Path=\"Hosts/Hosts.csproj\" /><Project Path=\"Friend/Friend.csproj\" /><Project Path=\"Multi/Multi.csproj\" /></Solution>"),
        ("Contracts/Contracts.csproj", Project(false)),
        ("Contracts/Contracts.cs", """
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Friend")]
            namespace Contracts;
            public interface IStore { void Save(int id); string Name { get; } event System.Action Changed; }
            public interface IRunner { void Run(); }
            public interface ILate { void Dispatch(); }
            public interface IEcho<T> { T Echo(T value); }
            public class OrderBase { public OrderBase(int id) { } public virtual void Ship() { } internal void Seal() { } protected virtual int Weight => 1; }
            public sealed class MarkAttribute : System.Attribute { }
            public enum Side { Buy, Sell }
            public record Line(int Price, Side Side) { public int Doubled => Price * 2; }
            internal class Hidden { internal static int Depth; internal void Peek() { } }
            """),
        ("Infra/Infra.csproj", Project(true, "Contracts")),
        ("Infra/Stores.cs", """
            namespace Infra;
            public class SqlStore : Contracts.IStore { public void Save(int id) { Changed?.Invoke(); } public string Name => "sql"; public event System.Action Changed; }
            public sealed class FileStore : Contracts.IStore, Contracts.IEcho<int> { void Contracts.IStore.Save(int id) { } string Contracts.IStore.Name => "file"; event System.Action Contracts.IStore.Changed { add { } remove { } } public int Echo(int value) => value; ~FileStore() { } }
            public partial class Special : Contracts.OrderBase { public override void Ship() { base.Ship(); } }
            public partial class Late : Contracts.ILate { }
            public partial class Model { private int _amount; public void Submit() { } public void Refresh() { Amount = 1; Submit(2); new Report().Ship(); } }
            public class Sink : System.IO.MemoryStream { public override void Flush() { } }
            public class Worker { public void Run() { } public void Finalize(int times) { } }
            public static class Texts { extension(string text) { public int Twirl => 2; public int Twist() => 1; } }
            """),
        ("Infra/Taken.cs", """
            namespace Infra;
            [Marked] public class Taker { public Orders One; public GenStore Two; public void Go(Special special) { special.Ship(); One = new Special("a"); Two.Save(1); } }
            public class Shipper : Orders { public Shipper() : base(2) { } public override void Ship() { } }
            """),
        ("Web/Web.csproj", Project(true, "Contracts")),
        ("Web/Controller.cs", """
            namespace Web;
            public class Controller(Contracts.IStore store, Contracts.OrderBase order, Contracts.IRunner runner, Contracts.IEcho<int> echo, Contracts.ILate late)
            {
                public string Post() { store.Save(echo.Echo(1)); order.Ship(); runner.Run(); late.Dispatch(); store.Changed += Out; return store.Name; }
                private void Out() { }
                public void Out(System.IO.Stream stream) => stream.Flush();
            }
            """),
        ("Other/Other.csproj", Project(true, "Contracts")),
        ("Other/Pages.cs", """
            namespace Other;
            public class Pages { public void Save(int id) { } public class GenStore { } public void Dispatch() { } }
            public class Report { public int Amount => 1; public void Submit(int extra) { } }
            public class Quiet { public static void Quietly() { Emitted.Quietly(); } }
            """),
        ("Hosts/Hosts.csproj", Project(true, "Contracts", "Infra")),
        ("Hosts/Hosts.cs", """
            using Infra;
            namespace Hosts;
            public class Runner : Worker, Contracts.IRunner { public int Turns => "a".Twirl + "c".Twist(); }
            public class Reader { public void Read(Model model, Report report, Quick quick, SqlStore store, Contracts.Line line) { model.Amount++; model.Submit(3); report.Ship(); store.Save(line.Price); _ = line with { Side = Contracts.Side.Sell }; using (quick) { } } }
            /// <summary><see cref="Infra.Model.Amount"/></summary>
            public class Documented : Special { public Documented() : base("x") { } }
            """),
        ("Hosts/Accessor.cs", "namespace Hosts; public class Accessor { public int Turned() => Infra.Texts.get_Twirl(\"b\"); }"),
        ("Hosts/Referred.cs", """
            namespace Hosts;
            /// <summary><see cref="Infra.Sql&#83;tore"/> <see cref="Infra.File&#x53;tore.Echo"/></summary>
            public class Referred { }
            """),
        ("Friend/Friend.csproj", Project(false, "Contracts")),
        ("Friend/Friend.cs", "namespace Friend; internal class Peeker { public void Go(Contracts.OrderBase order) { new Contracts.Hidden().Peek(); Contracts.Hidden.Depth = 1; order.Seal(); } }"),
        ("Multi/Multi.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework></TargetFramework><TargetFrameworks>netstandard2.0;net11.0</TargetFrameworks></PropertyGroup></Project>"),
        ("Multi/Forked.cs", """
            namespace Multi;
            public interface IForked { void Common(); }
            public class Forked : IForked { public void Common() { }
            #if NETSTANDARD2_0
                public void OldOnly() { Common(); }
            #else
                public void NewOnly(IForked other) { other.Common(); }
            #endif
            }
            """),
    ];

    private readonly string root = Path.Combine(Path.GetTempPath(), "terse-layered-" + Guid.NewGuid().ToString("N"));

    public string SolutionPath => Path.Combine(root, "Layered.slnx");

    public string Written(string file) => Path.Combine(root, file);

    public static async Task<LayeredSolution> WriteAsync(CancellationToken cancellationToken)
    {
        var solution = new LayeredSolution();

        foreach (var (path, text) in Files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(solution.Written(path)) ?? solution.root);
            await File.WriteAllTextAsync(solution.Written(path), text, cancellationToken);
        }

        await File.WriteAllBytesAsync(solution.Written("Layers.dll"), Compiled(), cancellationToken);

        return solution;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Project(bool isGenerating, params ReadOnlySpan<string> references)
    {
        var referenced = string.Concat(references.ToArray().Select(static name => $"<ProjectReference Include=\"../{name}/{name}.csproj\" />"));

        return $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{referenced}{(isGenerating ? "<Analyzer Include=\"../Layers.dll\" />" : string.Empty)}</ItemGroup></Project>";
    }

    private static byte[] Compiled()
    {
        var platform = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        var compilation = CSharpCompilation.Create(
            "Layers",
            [CSharpSyntaxTree.ParseText(Generator)],
            [.. platform.Split(Path.PathSeparator).Append(typeof(ISourceGenerator).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase).Select(static path => MetadataReference.CreateFromFile(path))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);

        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));

        return image.ToArray();
    }
}
