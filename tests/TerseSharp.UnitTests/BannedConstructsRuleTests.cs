using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class BannedConstructsRuleTests
{
    private const string OutFix = "return the value, or a record that holds every result";

    private const string PointerFix = "use Span<T>, MemoryMarshal or a SafeHandle instead of the pointer";

    private const string HidingFix = "give it another name, or make the inherited member virtual and override it";

    [Theory]
    [InlineData("region", "\n#region Fields\nint held;\n#endregion\n", "opens #region Fields", "delete the region, and split the type if it needs headings")]
    [InlineData("dynamic", "int Run(dynamic value) => 1;", "uses dynamic", "name the type, or test the value with a type pattern")]
    [InlineData("goto", "void Run() { goto done; done: return; }", "jumps with goto done;", "move the code to a method and return, or say it in the loop condition")]
    [InlineData("unsafe", "void Run() { unsafe { } }", "opens an unsafe block", PointerFix)]
    [InlineData("unsafe", "unsafe int Run(int* value) => *value;", "has the unsafe modifier", PointerFix)]
    [InlineData("finalizer", "~Sample() { }", "declares the finalizer ~Sample", "hold the handle in a SafeHandle and implement IDisposable")]
    [InlineData("publicField", "public int Count;", "Count is a public field that any code can change", "make it a property: public int Count { get; private set; }")]
    [InlineData("publicField", "public static int Count;", "Count is a public field that any code can change", "make it a property: public static int Count { get; private set; }")]
    [InlineData("staticMutableField", "static int count;", "count is static and can be reassigned", "make it static readonly, or keep the state in an object you pass in")]
    [InlineData("publicSetter", "public int Count { get; set; }", "Count has a public setter", "write init instead of set, or a private set with a method that names the change")]
    [InlineData("publicSetter", "public static int Count { get; set; }", "Count has a public setter", "write a private set with a method that names the change")]
    [InlineData("outParameter", "void Load(out int total) => total = 1;", "Load hands back total through an out parameter", OutFix)]
    [InlineData("outParameter", "void Tryout(out int total) => total = 1;", "Tryout hands back total through an out parameter", OutFix)]
    [InlineData("optionalParameter", "void Load(int page = 1) { }", "gives page a default value", "make page required, or add an overload without it")]
    [InlineData("optionalParameter", "Sample(int page = 1) { }", "gives page a default value", "make page required, or add an overload without it")]
    [InlineData("boolParameter", "public void Save(bool force) { }", "Save takes the bool force", "take an enum that names both cases, or write two methods")]
    [InlineData("tupleReturn", "public (int total, string) Load() => (1, string.Empty);", "Load returns a tuple", "return a readonly record struct LoadResult(int Total, string Item2)")]
    [InlineData("tupleReturn", "public Task<(int Total, int Page)> LoadAsync() => Task.FromResult((1, 2));", "LoadAsync returns a tuple", "return a readonly record struct LoadResult(int Total, int Page)")]
    [InlineData("memberHiding", "public new string ToString() => string.Empty;", "hides an inherited member with new", HidingFix)]
    public void Findings_ForABannedConstruct_NameIt(string construct, string member, string measured, string fix)
    {
        var probe = Banning(construct);

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Equal([(measured, fix, PolicyAction.Reject)], probe.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "", finding.Action)));
    }

    [Theory]
    [InlineData("region", "\n#pragma warning disable CS0169\nint held;\n#pragma warning restore CS0169\n")]
    [InlineData("dynamic", "int Run(int dynamic) => dynamic;")]
    [InlineData("goto", "void Run(int value) { switch (value) { case 1: goto case 2; case 2: goto default; default: break; } }")]
    [InlineData("unsafe", "[System.Runtime.InteropServices.DllImport(\"native\")] static extern unsafe int Read(int* value);")]
    [InlineData("unsafe", "unsafe static class Native { [System.Runtime.InteropServices.DllImport(\"native\")] public static extern int Read(int* value); }")]
    [InlineData("publicField", "public const int Size = 1; public readonly int Count = 1; int held; [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Point { public int X; }")]
    [InlineData("staticMutableField", "static readonly int Size = 1; const int Count = 1; int held; [ThreadStatic] static int depth;")]
    [InlineData("publicSetter", "public int A { get; private set; } public int B { get; init; } public int C => 1; int D { get; set; }")]
    [InlineData("publicSetter", "interface IOwner { string Name { get; } } class Site : System.ComponentModel.ISite { public string? Name { get; set; } public System.ComponentModel.IComponent Component => null!; public System.ComponentModel.IContainer? Container => null; public bool DesignMode => false; public object? GetService(Type type) => null; }")]
    [InlineData("publicSetter", "[Parameter] public int Page { get; set; } sealed class ParameterAttribute : Attribute { }")]
    [InlineData("publicSetter", "public int Page { get => 1; set => SetValue(value); } void SetValue(int value) { }")]
    [InlineData("outParameter", "bool TryLoad(out int total) { total = 1; return true; } void Deconstruct(out int a, out int b) => a = b = 1; void Load(ref int total) { }")]
    [InlineData("outParameter", "[System.Runtime.InteropServices.DllImport(\"native\")] static extern int Read(out int value);")]
    [InlineData("optionalParameter", "void Load(CancellationToken stop = default) { } void Log([System.Runtime.CompilerServices.CallerMemberName] string name = \"\") { }")]
    [InlineData("boolParameter", "public void Dispose(bool disposing) { } void Save(bool force) { } public void Read(out bool found) => found = true; public void Mark(bool? state) { }")]
    [InlineData("boolParameter", "[Theory] public void Save_Works(bool force) { } sealed class TheoryAttribute : Attribute { }")]
    [InlineData("boolParameter", "public static void SetShown(Sample target, bool shown) => target.SetValue(shown); void SetValue(object value) { } public void Hook(ref bool handled) { }")]
    [InlineData("boolParameter", "[McpServerTool] public void Read(bool verbose) { } sealed class McpServerToolAttribute : Attribute { }")]
    [InlineData("optionalParameter", "[HttpGet] public void List(int page = 1) { } sealed class HttpGetAttribute : Attribute { }")]
    [InlineData("tupleReturn", "(int, int) Load() => (1, 2); public int Sum((int, int) pair) => pair.Item1;")]
    [InlineData("memberHiding", "object Run() => new object(); interface IBase { object Get(); } interface INext : IBase { new string Get(); }")]
    public void Findings_ForAnInnocentLookAlike_IsSilent(string construct, string member)
    {
        var probe = Banning(construct);

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Empty(probe.Measured(Class(member)));
    }

    [Theory]
    [InlineData("dynamic", "dynamic Run(dynamic value)")]
    [InlineData("outParameter", "void Run(out int value)")]
    [InlineData("optionalParameter", "void Run(int value = 1)")]
    [InlineData("boolParameter", "void Run(bool value)")]
    [InlineData("tupleReturn", "(int, int) Run(int value)")]
    public void Findings_ForADictatedSignature_BlameOnlyTheContract(string construct, string signature)
    {
        var probe = Banning(construct);
        var contract = Class("interface IContract { " + signature + "; } abstract class Base { public abstract " + signature + "; }");
        var body = " => throw new NotSupportedException();";
        var source = Class("interface IContract { " + signature + "; } abstract class Base { public abstract " + signature + "; } class Direct : IContract { public " + signature + body + " } class Explicit : IContract { " + signature.Replace(" Run(", " IContract.Run(", StringComparison.Ordinal).Replace(" = 1", "", StringComparison.Ordinal) + body + " } class Derived : Base { public override " + signature + body + " }");

        Assert.Empty(probe.Errors(source));
        Assert.NotEmpty(probe.Measured(contract));
        Assert.Equal(probe.Measured(contract), probe.Measured(source));
    }

    [Fact]
    public void Findings_ForSeveralTypesInOneFile_NameEachAfterTheFirst()
    {
        const string Source = "namespace Shop; class Order { class Line { } } class Order<T> { } partial class Cart { } partial class Cart { } enum State { Open } file class Helper { }";
        var probe = Banning("multipleTypesPerFile");

        Assert.Empty(probe.Errors(Source));
        Assert.Equal([("declares Cart beside Order in one file", "move it to Cart.cs"), ("declares State beside Order in one file", "move it to State.cs")], probe.Findings(Source).Select(static finding => (finding.Measured, finding.Fix ?? "")));
        Assert.Empty(probe.Measured("namespace Shop; class Order { class Line { } }"));
        Assert.Equal(["declares Order beside Cart in one file", "declares State beside Cart in one file"], (probe with { Path = "Cart.Totals.cs" }).Measured(Source));
    }

    [Fact]
    public void Findings_WithAnOlderLanguage_OfferAFormThatCompiles()
    {
        var old = LanguageVersion.CSharp7_3;

        Assert.Equal(["write a private set with a method that names the change"], (Banning("publicSetter") with { Language = old }).Findings(Class("public int Count { get; set; }")).Select(static finding => finding.Fix));
        Assert.Equal(["return a small type with the members int Total, int Item2"], (Banning("tupleReturn") with { Language = old }).Findings(Class("public (int total, int) Load() => (1, 2);")).Select(static finding => finding.Fix));
    }

    [Fact]
    public void Findings_WithoutASwitch_AreNone()
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedConstructs);

        Assert.Empty(probe.Measured(Class("public static int Count; public void Save(bool force, int page = 1) { }")));
    }

    [Fact]
    public void Shapes_CoverEveryConstructTheConfigKnows()
    {
        var names = BannedConstructsRule.Shapes.Select(static shape => shape.Name).Distinct(StringComparer.Ordinal).ToArray();
        var options = PolicySettings.Parse("{\"policy\":{\"bans\":{\"constructs\":{" + string.Join(",", names.Select(static name => "\"" + name + "\":true")) + "}}}}");

        Assert.Empty(options.Ignored);
        Assert.Equal(14, names.Length);
    }

    private static CodeRuleProbe Banning(string construct) =>
        new(PolicyRule.BannedConstructs) { Policy = "{\"policy\":{\"bans\":{\"constructs\":{\"" + construct + "\":\"reject\"}}}}" };

    private static string Class(string member) => "using System; using System.Threading; using System.Threading.Tasks; class Sample { " + member + " }";
}
