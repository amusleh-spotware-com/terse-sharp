using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ImmutableDataRuleTests
{
    private const string Usings = "using System.Collections.Generic; using System.Linq; ";

    private const string EntityFramework = "namespace Microsoft.EntityFrameworkCore { public class DbContext { } }";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ImmutableData);

    [Theory]
    [InlineData("public sealed class Order { public decimal Total { get; set; } }", "class Order only holds data that can change", "public sealed record Order, with init instead of set, and a copy made using with where it changes; equal values then compare equal")]
    [InlineData("sealed class Order { public decimal Total { get; init; } }", "class Order only holds data", "sealed record Order; equal values then compare equal")]
    [InlineData("class Order<T> { public T? Value { get; set; } }", "class Order only holds data that can change", "record Order<T>, with init instead of set, and a copy made using with where it changes; equal values then compare equal, and a derived class becomes a record too")]
    [InlineData("record Order { public decimal Total { get; set; } }", "property Total can be set after construction", "public decimal Total { get; init; }, and a copy made using with where it changes")]
    [InlineData("class Meter { public int Step { get; set; } public int Next(int value) => value + Step; }", "property Step can be set after construction", "public int Step { get; init; }")]
    [InlineData("struct Range(int start) { public int Start() => start; }", "struct Range is not readonly", "readonly struct Range")]
    [InlineData("record Order { private int count = 1; public int Count => count; }", "field count of record Order is not readonly", "private readonly int count")]
    [InlineData("struct Point { public int X; public int Y; }", "struct Point can change after construction: X, Y", "readonly struct Point, with X, Y readonly or init; a change returns a new Point")]
    [InlineData("record struct Money(decimal Amount);", "record struct Money can change after construction: Amount", "readonly record struct Money")]
    [InlineData("struct Mark { public Mark(int value) => Value = value; public int Value { get; } }", "struct Mark is not readonly", "readonly struct Mark")]
    [InlineData("static class Cache { private static int hits; public static int Next() => ++hits; }", "static field hits can change while the program runs", "a static readonly field, or an object that is passed in")]
    [InlineData("static class Clock { public static int Offset { get; set; } }", "static property Offset can change while the program runs", "a static get-only property, or an object that is passed in")]
    public void Findings_ForDataThatCanChange_OfferTheImmutableForm(string source, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("public sealed class Shop { public List<int> Find() => []; }", "Find hands out a List<int> that callers can change", "declare it as IReadOnlyList<int>, or ImmutableArray<int> when it never changes")]
    [InlineData("public interface IStock { System.Threading.Tasks.Task<Dictionary<string, int>> Count(); }", "Count hands out a Dictionary<string, int> that callers can change", "declare it as IReadOnlyDictionary<string, int>, or FrozenDictionary<string, int> when it never changes")]
    [InlineData("public sealed class Tags { public HashSet<string> Names { get; } = []; public int Size() => Names.Count; }", "Names hands out a HashSet<string> that callers can change", "declare it as IReadOnlySet<string>, or FrozenSet<string> when it never changes")]
    [InlineData("public static class Sum { public static int Of(List<int> values) { var total = values.Count + values[0] + values.Max(); foreach (var value in values) total += value; return total; } }", "parameter values is a List<int> that is only read", "take IReadOnlyList<int>")]
    public void Findings_ForAMutableCollectionInAPublicSignature_OfferTheReadOnlyView(string source, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Usings + source));

        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("string Clean(string name) { name = name.Trim(); return name; }", "assigns the parameter name", "keep the new value in its own local: var next = name.Trim()")]
    [InlineData("int Grow(int size, int by) { size *= by + 1; return size; }", "assigns the parameter size", "keep the new value in its own local: var next = size * (by + 1)")]
    [InlineData("string Named(string? name) { name ??= \"none\"; return name; }", "assigns the parameter name", "keep the new value in its own local: var next = name ?? \"none\"")]
    [InlineData("System.Func<int> Make(System.Func<int>? make) { make ??= () => 1; return make; }", "assigns the parameter make", "keep the new value in its own local: var next = make ?? (() => 1)")]
    [InlineData("int Cap(int value) { if (value > 9) value = 9; return value; }", "assigns the parameter value", "keep the new value in its own local: var next = value > 9 ? 9 : value")]
    [InlineData("int Size(int value) { var count = 1; while (value > 9) { value /= 10; count++; } return count; }", "assigns the parameter value", "start a local before the loop and change that: var current = value")]
    [InlineData("void Fill(List<int> found) { found.Add(1); found.Add(2); }", "calls Add on the argument found", "return the new items and let the caller add them")]
    [InlineData("void Drop(IDictionary<string, int>? found) => found?.Clear();", "calls Clear on the argument found", "return a new collection and leave found as it was")]
    public void Findings_ForAChangedArgument_NameIt(string member, string measured, string fix)
    {
        var source = Usings + "static class Sample { static " + member + " }";
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("public class Meter { public int Step { get; set; } public int Twice() => Step * 2; }")]
    [InlineData("[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Tests\")] class Meter { public int Step { get; set; } public int Twice() => Step * 2; }")]
    [InlineData("sealed class Pair(int left) { public int Left { get; } = left; }")]
    [InlineData("struct Tally { private int seen; public int Add() => ++seen; }")]
    [InlineData("sealed class Window { public int Hits { get; set; } } static class Count { static int Up(Window window) => window.Hits++; }")]
    [InlineData("sealed class OrderOptions { public int Limit { get; set; } }")]
    [InlineData("sealed class Row : System.ComponentModel.INotifyPropertyChanged { public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged; public int Size { get; set; } public void Raise() => PropertyChanged?.Invoke(this, new(nameof(Size))); }")]
    [InlineData("sealed class Row { [System.Text.Json.Serialization.JsonPropertyName(\"s\")] public int Size { get; set; } }")]
    [InlineData("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Header { public int Size; }")]
    [InlineData("sealed class Query { public int Size { get; set; } public string Build() => \"top \" + Size; }")]
    [InlineData("sealed class LostException : System.Exception { public int Size { get; set; } }")]
    [InlineData("ref struct Cursor { public int At; }")]
    [InlineData("readonly record struct Money(decimal Amount);")]
    [InlineData("struct Steps { private int at; public bool MoveNext() => ++at < 3; }")]
    [InlineData("interface IStep { int Step { get; set; } } struct Meter : IStep { public int Step { get; set; } }")]
    [InlineData("interface IStep { int Step { get; set; } } class Meter : IStep { public int Step { get; set; } public int Twice() => Step * 2; }")]
    [InlineData("record Order { private int? hash; public int Hash() => hash ??= 5; }")]
    [InlineData("class Meter { public int Step { get; private set; } public void Next() => Step++; }")]
    [InlineData("class Meter { public int Step { get; set; } public void Next() => Step++; }")]
    [InlineData("class Meter { public virtual int Step { get; set; } public int Twice() => Step * 2; }")]
    [InlineData("static class Cache { private static readonly int[] Hits = [1]; private const int Size = 2; public static int Sum => Hits[0] + Size; }")]
    [InlineData("static class Cache { [System.ThreadStatic] private static int hits; public static int Next() => ++hits; }")]
    [InlineData("class Shop { public List<int> Find() => []; }")]
    [InlineData("public static class Lists { public static void Fill(this List<int> items) => items.Add(1); }")]
    [InlineData("public sealed class Shop { private readonly List<int> found; public Shop(List<int> items) { found = items; } public int Size() => found.Count; }")]
    [InlineData("static class Reader { static bool Read(out int value) { value = 1; return true; } }")]
    [InlineData("static class Setup { static System.Action<List<int>> Fill() => items => items.Add(1); }")]
    [InlineData("interface IFill { void Into(List<int> items); } sealed class Fill : IFill { public void Into(List<int> items) => items.Add(1); }")]
    [InlineData("static class Look { static IEnumerable<int> Back(IEnumerable<int> items) => items.Reverse(); }")]
    public void Findings_ForDataThatMustChange_AreEmpty(string source)
    {
        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Empty(Probe.Measured(Usings + source));
    }

    [Fact]
    public void Findings_ForAnEntityWhereEntityFrameworkIsUsed_AreEmpty()
    {
        const string Source = "sealed class Order { public int OrderId { get; set; } public decimal Total { get; set; } }";

        Assert.Empty((Probe with { Others = [EntityFramework] }).Measured(Source));
        Assert.Equal(["class Order only holds data that can change"], Probe.Measured(Source));
    }

    [Theory]
    [InlineData("class Meter { public int Step { get; set; } public int Twice() => Step * 2; }", "static class Tune { static void Up(Meter meter) => meter.Step = 4; }")]
    [InlineData("class Meter { public int Step { get; set; } public int Twice() => Step * 2; }", "class Tune { public Tune(Meter meter) => meter.Step = 4; }")]
    [InlineData("public class Product { public int Count { get; set; } }", "namespace System.Windows { public class DependencyObject { } }")]
    public void Findings_ForAPropertySetOutsideItsFile_AreEmpty(string source, string other)
    {
        Assert.Empty((Probe with { Others = [other] }).Measured(source));
        Assert.Empty((Probe with { Others = [source] }).Errors(other));
    }

    [Fact]
    public void Findings_WhereTheSyntaxDoesNotCompile_OfferTheFormThatDoes()
    {
        var older = Probe with { Language = LanguageVersion.CSharp7_3 };

        Assert.Empty(older.Measured("sealed class Order { public decimal Total { get; set; } }"));
        Assert.Empty(older.Measured("class Meter { public int Step { get; set; } public int Next(int value) => value + Step; }"));
        Assert.Equal(["readonly struct Point, with X readonly or get-only; a change returns a new Point"], older.Findings("struct Point { public int X; }").Select(static finding => finding.Fix));
        Assert.Empty((Probe with { Language = LanguageVersion.CSharp7 }).Measured("struct Point { public int X; }"));
    }
}
