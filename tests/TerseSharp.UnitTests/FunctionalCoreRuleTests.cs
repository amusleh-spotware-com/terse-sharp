using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class FunctionalCoreRuleTests
{
    private const string Usings = "using System.Collections.Generic; ";

    private const string DirectOnly = " (this rule sees direct calls only)";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.FunctionalCore);

    [Theory]
    [InlineData("string Load(string path) => System.IO.File.ReadAllText(path);", "uses File.ReadAllText, which touches files", "take the content as a parameter and let the caller read or write the file")]
    [InlineData("System.DateTime Next() => System.DateTime.UtcNow.AddDays(1);", "uses DateTime.UtcNow, which reads the clock", "take the time as a parameter")]
    [InlineData("System.DateTimeOffset Next(System.TimeProvider clock) => clock.GetUtcNow();", "uses TimeProvider.GetUtcNow, which reads the clock", "take the time as a parameter")]
    [InlineData("int Roll() => new System.Random().Next(6);", "uses new Random, which gives another value on every call", "take the value as a parameter")]
    [InlineData("int Print(int value) { System.Console.WriteLine(value); return value; }", "uses Console.WriteLine, which uses the console", "return the text and let the caller print it")]
    [InlineData("System.Threading.Tasks.Task<string> Ask(System.Net.Http.HttpClient client) => client.GetStringAsync(\"/a\");", "uses HttpClient.GetStringAsync, which uses the network", "take the response as a parameter and let the caller send the request")]
    [InlineData("string? Key() => System.Environment.GetEnvironmentVariable(\"KEY\");", "uses Environment.GetEnvironmentVariable, which depends on the machine", "take the setting as a parameter")]
    [InlineData("object? Run() => System.Diagnostics.Process.Start(\"a\");", "uses Process.Start, which works with a process", "take its output as a parameter and let the caller run it")]
    public void Findings_ForAnImpureCallInTheCore_AskForTheValue(string member, string measured, string fix)
    {
        var source = "static class Sample { static " + member + " }";
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix + DirectOnly), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("static class Cache { private static int hits; static int Read() => hits + hits; }", "uses Cache.hits, static state that can change", "take hits as a parameter, and return the new value where this changes it")]
    [InlineData("static class Save { static void Apply(int value) { } }", "Apply returns no value, so it can only work by side effect", "return the new value and let the caller store it")]
    [InlineData("static class Save { static System.Threading.Tasks.Task Apply() => System.Threading.Tasks.Task.CompletedTask; }", "Apply returns no value, so it can only work by side effect", "return the new value and let the caller store it")]
    [InlineData("sealed class Counter { private int count; int Add(int value) { count += value; this.count++; return count; } }", "changes count outside a constructor", "return a new Counter that holds the changed values")]
    [InlineData("sealed record Order { public decimal Total { get; set; } decimal Pay() { Total = 0; return Total; } }", "changes Total outside a constructor", "return a changed copy using with")]
    [InlineData("sealed class Order { public decimal Total { get; set; } } static class Pay { static decimal Off(Order order) { order.Total = 1; return order.Total; } }", "changes the argument order", "return a changed copy of order")]
    [InlineData("static class Fill { static int Into(int[] items) { items[0] = 1; return items.Length; } }", "changes the argument items", "return a changed copy of items")]
    [InlineData("static class Fill { static int Into(List<int> items) { items.Add(1); return items.Count; } }", "calls Add on the argument items", "return the new items and let the caller add them")]
    [InlineData("sealed class Feed { public event System.Action? Changed; bool Quiet => Changed is null; }", "declares the event Changed", "return the change as a value, or take a callback")]
    [InlineData("class Store { public int Read() => 1; } sealed class Local : Store { }", "class Local inherits behaviour from Store", "call the shared logic as a function, or take a Store as a parameter")]
    [InlineData("static class Fee { static int Of(bool pro) { var fee = 10; if (pro) fee = 5; return fee; } }", "assigns the local fee in more than one place", "compute fee once, in a conditional or a switch expression")]
    [InlineData("static class Fee { static int Of(bool pro) { int fee; if (pro) fee = 5; else fee = 9; return fee; } }", "assigns the local fee in more than one place", "compute fee once, in a conditional or a switch expression")]
    [InlineData("static class Fee { static int Of(bool pro) { var fee = 10; if (pro) fee = fee / 2; return fee; } }", "assigns the local fee in more than one place", "give the new value its own name: var next = pro ? fee / 2 : fee")]
    [InlineData("static class Fee { static int Of(int value) { var fee = value; fee = fee + 1; return fee; } }", "assigns the local fee in more than one place", "give the new value its own name: var next = fee + 1")]
    public void Findings_ForASideEffectInTheCore_NameIt(string source, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Usings + source));

        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("static class Dice { static int Roll(int seed) => new System.Random(seed).Next(6); }")]
    [InlineData("static class Text { static string Line() => \"a\" + System.Environment.NewLine + nameof(System.DateTime.Now); }")]
    [InlineData("static class Text { static string Name(string path) => System.IO.Path.GetFileName(path); }")]
    [InlineData("sealed class Held : System.IDisposable { public void Dispose() { } }")]
    [InlineData("static class Guard { static void ThrowIfZero(int value) { if (value is 0) throw new System.ArgumentException(\"zero\"); } }")]
    [InlineData("static class Split { static void Halves(int value, out int half) { half = value / 2; } }")]
    [InlineData("interface ISink { void Take(int value); } sealed class Sink : ISink { public void Take(int value) { } }")]
    [InlineData("static class Sum { static int Of(int[] values) { var total = 0; foreach (var value in values) total += value; return total; } }")]
    [InlineData("static class Read { static int Of(string text) { var value = 0; try { value = int.Parse(text); } catch (System.FormatException) { } return value; } }")]
    [InlineData("static class Swap { static int Of(int left, int right) { var low = left; var high = right; if (low > high) (low, high) = (high, low); low = low - 1; return high - low; } }")]
    [InlineData("struct Point { public int X; } static class Move { static Point Right(Point point) { point.X++; return point; } }")]
    [InlineData("static class Fill { static int Into(System.Span<int> target) { target[0] = 1; return 1; } }")]
    [InlineData("static class Make { static List<int> Two() { var made = new List<int>(); made.Add(1); return made; } }")]
    [InlineData("static class Rates { private static readonly int[] Known = [1]; private const int Base = 2; static int First() => Known[0] + Base; }")]
    [InlineData("sealed class Order { public Order(int size) { Size = size; } public int Size { get; init; } static Order Big() => new(1) { Size = 9 }; }")]
    [InlineData("abstract class Shape { public abstract double Area(); } sealed class Dot : Shape { public override double Area() => 0; }")]
    [InlineData("sealed class Row : System.ComponentModel.INotifyPropertyChanged { public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged; bool Quiet => PropertyChanged is null; }")]
    public void Findings_ForAPureCore_AreEmpty(string source)
    {
        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Empty(Probe.Measured(Usings + source));
    }

    [Fact]
    public void Findings_UnderAnOverride_AreForThatFolderOnly()
    {
        var options = PolicySettings.Parse("""{"policy":{"overrides":[{"paths":["src/Domain/"],"rules":{"functionalCore":"reject"}}]}}""");

        Assert.Empty(options.Ignored);
        Assert.Equal([PolicyAction.Reject], Actions(options, "src/Domain/Feed.cs"));
        Assert.Empty(Actions(options, "src/App/Feed.cs"));
    }

    private static PolicyAction[] Actions(PolicyOptions options, string path)
    {
        var token = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText("class Feed { public event System.Action Changed; }", path: path, cancellationToken: token);
        var compilation = CSharpCompilation.Create("core", [tree], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var context = new RuleContext(PolicyScope.For(options, path).Options, compilation.GetSemanticModel(tree)) { Path = path, Compilations = [compilation] };

        return [.. CodeRuleScan.Findings(tree.GetRoot(token), context, null).Where(static finding => finding.Rule is PolicyRule.FunctionalCore).Select(static finding => finding.Action)];
    }
}
