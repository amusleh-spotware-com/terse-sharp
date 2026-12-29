using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class InheritanceRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.Inheritance);

    [Theory]
    [InlineData(
        "class Store { public void Save() { } } sealed class Audit : Store { void Run() { Save(); } }",
        "Audit derives from the concrete class Store",
        "take Store as a constructor parameter, keep it in a private readonly field and forward Save; give both an interface when callers take Store")]
    [InlineData(
        "class Store { } sealed class Audit : Store { }",
        "Audit derives from the concrete class Store",
        "take Store as a constructor parameter, keep it in a private readonly field and forward the members you use; give both an interface when callers take Store")]
    [InlineData(
        "abstract class Report { public void Print() { Body(); } public abstract void Body(); } sealed class Sales : Report { public override void Body() { } }",
        "Sales derives from Report, an abstract class with state or behaviour",
        "make Report sealed and pass Body in as an interface or a delegate; add an interface when callers take Report")]
    [InlineData(
        "abstract class Counter { int count; public int Next() => ++count; } sealed class Orders : Counter { }",
        "Orders derives from Counter, an abstract class with state or behaviour",
        "make Counter sealed and pass what varies in as an interface or a delegate; add an interface when callers take Counter")]
    [InlineData(
        "abstract class Port { public abstract void Send(); public abstract int Size { get; } } sealed class Mail : Port { public override void Send() { } public override int Size => 1; }",
        "Mail derives from Port, which has only abstract members",
        "make Port an interface and implement it")]
    [InlineData(
        "abstract record Shape; sealed record Circle(double Radius) : Shape;",
        "Circle derives from Shape, an open abstract record that only carries data",
        "write closed record Shape with each case sealed, or a union")]
    [InlineData(
        "abstract class Entity { public int Id { get; init; } } sealed class Order : Entity { }",
        "Order derives from Entity, an open abstract class that only carries data",
        "write closed class Entity with each case sealed, or a union")]
    [InlineData(
        "class Buffer : System.IO.MemoryStream { } sealed class Pooled : Buffer { }",
        "Pooled derives from the concrete class Buffer",
        "derive from MemoryStream directly and take what Buffer adds as a constructor parameter")]
    public void Findings_ForABaseOfTheSolution_FitTheMessageToIt(string code, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(code));
        var finding = Assert.Single(Probe.Findings(code));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("sealed class Buffer : System.IO.MemoryStream { }")]
    [InlineData("interface IOrder { } sealed class Order : IOrder { }")]
    [InlineData("closed record Shape; sealed record Circle : Shape;")]
    [InlineData("class Rejected : System.Exception { } sealed class LimitRejected : Rejected { }")]
    [InlineData("class Marker : System.Attribute { } sealed class Special : Marker { }")]
    public void Findings_ForABaseThatIsAllowed_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Theory]
    [InlineData("class Order { public virtual void Ship() { } }", "Ship is virtual, which opens Order to derived classes", "take the step that varies as an interface or a delegate instead")]
    [InlineData("class Order { protected int Count { get; } }", "Count is protected, which opens Order to derived classes", "make it private, or pass it to the class that needs it")]
    [InlineData("class Order { protected int count; }", "count is protected, which opens Order to derived classes", "make it private, or pass it to the class that needs it")]
    [InlineData("abstract class Order { protected abstract void Ship(); }", "Ship is protected abstract, which opens Order to derived classes", "take the step that varies as an interface or a delegate instead")]
    [InlineData("class Order { public virtual int this[int index] => index; }", "the indexer is virtual, which opens Order to derived classes", "take the step that varies as an interface or a delegate instead")]
    public void Findings_ForAnOpenMember_NameIt(string code, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(code));
        var finding = Assert.Single(Probe.Findings(code));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("sealed class Buffer : System.IO.MemoryStream { protected override void Dispose(bool disposing) { } }")]
    [InlineData("closed record Shape { protected int Id { get; init; } } sealed record Circle : Shape;")]
    [InlineData("closed record Shape; record Circle : Shape { public virtual int Size => 1; }")]
    [InlineData("interface IOrder { virtual int Size => 1; }")]
    [InlineData("class Order { private int count; public int Next() => ++count; }")]
    public void Findings_ForAMemberThatOpensNothing_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Theory]
    [InlineData("Main.xaml.cs", "class Shell { } partial class Main : Shell { protected void Load() { } }")]
    [InlineData("Greeter.g.cs", "class GreeterBase { } sealed class Greeter : GreeterBase { }")]
    public void Findings_ForMarkupAndGeneratedBases_StaySilent(string path, string code) =>
        Assert.Empty((Probe with { Path = path }).Measured(code));

    [Theory]
    [InlineData(
        "abstract record Notice { private Notice() { } public sealed record Said(string Text) : Notice; public static Notice Read(string text) => new Said(text); }",
        "write closed record Notice with each case sealed, or a union")]
    [InlineData(
        "[System.AttributeUsage(System.AttributeTargets.Class)] sealed class RouteAttribute : System.Attribute { } [Route, System.Obsolete] class Desk : System.IO.MemoryStream { } sealed class OrderDesk : Desk { }",
        "derive from MemoryStream directly and take what Desk adds as a constructor parameter; repeat its attributes Route")]
    [InlineData(
        "class Pump : System.IDisposable { public void Dispose() => Dispose(true); protected virtual void Dispose(bool disposing) { } }",
        "write sealed on Pump and release in Dispose() itself")]
    public void Findings_ForAShapeOfTheCorpus_OfferAFixThatHolds(string code, string fix)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Equal([fix], Probe.Findings(code).Select(static finding => finding.Fix));
    }

    [Theory]
    [InlineData("class Rejected : System.Exception { public virtual string Origin => \"\"; }")]
    [InlineData("class Order { public virtual System.Collections.Generic.List<int> Lines { get; set; } = []; }")]
    [InlineData("abstract class Message { public int Id { get; init; } } sealed class Message<T> : Message { }")]
    public void Findings_ForAShapeOfTheCorpusThatIsFine_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Fact]
    public void Findings_WithAllowedBases_LeaveTheNamedBaseAndItsMembers()
    {
        var allowed = Probe with { Policy = """{"policy":{"rules":{"inheritance":{"allowedBases":["*Base"]}}}}""" };

        Assert.Equal(
            ["Audit derives from the concrete class Store"],
            allowed.Measured("class ViewBase { public virtual void Load() { } } sealed class View : ViewBase { } class Store { } sealed class Audit : Store { }"));
    }

    [Fact]
    public void Findings_ForADataBaseBeforeClosedTypes_StaySilent() =>
        Assert.Empty((Probe with { Language = LanguageVersion.CSharp13 }).Measured("abstract record Shape; sealed record Circle(double Radius) : Shape;"));
}
