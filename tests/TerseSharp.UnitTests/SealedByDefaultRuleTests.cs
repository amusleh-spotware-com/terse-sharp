using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SealedByDefaultRuleTests
{
    private const string Reason = " is not sealed, static, abstract or closed, and nothing derives from it";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.SealedByDefault);

    [Theory]
    [InlineData("class Order { }", "class Order", "sealed class Order")]
    [InlineData("public record Order(int Id);", "record Order", "public sealed record Order")]
    [InlineData("public partial class Order { }", "class Order", "public sealed partial class Order")]
    [InlineData("class Box<T> { }", "class Box", "sealed class Box<T>")]
    [InlineData("sealed class Outer { class Inner { } }", "class Inner", "sealed class Inner")]
    [InlineData("record Order { public override string ToString() => \"\"; }", "record Order", "sealed record Order")]
    [InlineData("class Buffer : System.IO.MemoryStream { protected override void Dispose(bool disposing) { } }", "class Buffer", "sealed class Buffer")]
    public void Findings_ForAClassThatSaysNothing_OfferSealed(string code, string named, string header)
    {
        Assert.Empty(Probe.Errors(code));
        var finding = Assert.Single(Probe.Findings(code));
        Assert.Equal(named + Reason, finding.Measured);
        Assert.Equal("write " + header + ", or name it in openTypes when a proxy, a mock or a caller derives from it", finding.Fix);
    }

    [Theory]
    [InlineData("sealed class Order { }")]
    [InlineData("static class Order { }")]
    [InlineData("abstract class Order { }")]
    [InlineData("closed record Shape; sealed record Circle : Shape;")]
    [InlineData("struct Order { }")]
    [InlineData("readonly record struct Order(int Id);")]
    [InlineData("interface IOrder { }")]
    [InlineData("class Base { } sealed class Child : Base { }")]
    [InlineData("class Base<T> { } sealed class Child : Base<int> { }")]
    [InlineData("sealed class Outer { class Base { } sealed class Child : Base { } }")]
    [InlineData("class Entity { } sealed class Store<T> where T : Entity { }")]
    [InlineData("class Entity { } static class Store { static void Save<T>(T item) where T : Entity { } }")]
    [InlineData("class Order { public virtual void Ship() { } }")]
    [InlineData("class Order { protected void Ship() { } }")]
    [InlineData("class Order { private protected int count; }")]
    [InlineData("class Order { public int Count { get; protected set; } }")]
    public void Findings_ForAClassThatSaysWhoDerives_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Theory]
    [InlineData("partial class Order { }", "sealed partial class Order { }")]
    [InlineData("partial class Order { }", "partial class Order { public virtual void Ship() { } }")]
    [InlineData("class Order { }", "sealed class Special : Order { }")]
    [InlineData("public class Speed { [BenchmarkDotNet.Attributes.Benchmark] public void Run() { } }", "namespace BenchmarkDotNet.Attributes { public sealed class BenchmarkAttribute : System.Attribute { } }")]
    public void Findings_WhenAnotherFileDecides_StaysSilent(string code, string other)
    {
        var probe = Probe with { Others = [other] };

        Assert.Empty(probe.Errors(code));
        Assert.Empty(probe.Measured(code));
    }

    [Theory]
    [InlineData("Main.xaml.cs")]
    [InlineData("Main.axaml.cs")]
    [InlineData("Main.razor.cs")]
    public void Findings_ForAMarkupPartial_LeaveItAndJudgeTheClassBesideIt(string path) => Assert.Equal(
        ["class Helper" + Reason],
        (Probe with { Path = path }).Measured("partial class Main { } class Helper { }"));

    [Fact]
    public void Findings_WithPublicFalse_JudgeOnlyWhatCallersCannotSee()
    {
        var hidden = Probe with { Policy = """{"policy":{"rules":{"sealedByDefault":{"public":false}}}}""" };

        Assert.Equal(
            ["class Line" + Reason, "class Inner" + Reason],
            hidden.Measured("public class Order { } class Line { } static class Hidden { public class Inner { } }"));
    }

    [Fact]
    public void Findings_WithOpenTypes_LeaveTheNamedOnes()
    {
        var open = Probe with { Policy = """{"policy":{"rules":{"sealedByDefault":{"openTypes":["*Proxy","Shop.Domain.*"]}}}}""" };

        Assert.Equal(
            ["class Line" + Reason],
            open.Measured("class OrderProxy { } namespace Shop.Domain { class Order { } } namespace Shop { class Line { } }"));
    }

    [Fact]
    public void Findings_ForAnOldLanguage_StillOfferSealed() =>
        Assert.Equal(["class Order" + Reason], (Probe with { Language = LanguageVersion.CSharp7_3 }).Measured("class Order { }"));
}
