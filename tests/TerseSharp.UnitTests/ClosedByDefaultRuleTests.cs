using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ClosedByDefaultRuleTests
{
    private const string Shapes = "closed record Shape; sealed record Circle(double Radius) : Shape; sealed record Square(double Side) : Shape; ";

    private const string Kinds = "enum OutcomeKind { Ok, Failed } ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ClosedByDefault);

    private static readonly CodeRuleProbe Older = Probe with { Language = LanguageVersion.CSharp13 };

    [Theory]
    [InlineData("abstract record Shape; sealed record Circle : Shape;", "record Shape", "closed record Shape")]
    [InlineData("abstract class Shape { } class Circle : Shape { } sealed class Square : Shape { }", "class Shape", "closed class Shape, with sealed or closed on Circle")]
    [InlineData("public abstract class Shape { }", "class Shape", "public closed class Shape, with sealed or closed on every case")]
    [InlineData("abstract record Result<T>; sealed record Ok<T>(T Value) : Result<T>;", "record Result", "closed record Result<T>")]
    public void Findings_ForAnAbstractBase_OfferClosed(string code, string named, string header)
    {
        Assert.Empty(Probe.Errors(code));
        var finding = Assert.Single(Probe.Findings(code));
        Assert.Equal("abstract " + named + " does not tell the compiler its cases, so no switch over it is exhaustive", finding.Measured);
        Assert.Equal("write " + header, finding.Fix);
    }

    [Theory]
    [InlineData("closed record Shape; sealed record Circle : Shape;")]
    [InlineData("abstract record Shape; sealed record Tagged<T>(T Value) : Shape;")]
    [InlineData("sealed class Shape { }")]
    public void Findings_ForABaseThatCannotOrNeedNotClose_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Fact]
    public void Findings_WithOpenTypes_LeaveTheNamedBase()
    {
        var open = Probe with { Policy = """{"policy":{"rules":{"closedByDefault":{"openTypes":["*Plugin"]}}}}""" };

        Assert.Empty(open.Measured("public abstract class ChartPlugin { }"));
    }

    [Theory]
    [InlineData("abstract record Shape; sealed record Circle : Shape;")]
    [InlineData(Kinds + "sealed record Outcome(OutcomeKind Kind, string? Value, string? Error);")]
    public void Findings_BeforeClosedTypes_StaySilent(string code) => Assert.Empty(Older.Measured(code));

    [Theory]
    [InlineData("Shape shape", "Circle => 1, _ => 2", "name what it stands for, Square, so the compiler reports the next case")]
    [InlineData("Shape shape", "Circle => 1, Square => 2, _ => 3", "drop it, so the compiler reports the next case")]
    [InlineData("Shape shape", "Circle { Radius: > 1 } => 1, Square => 2, _ => 3", "name what it stands for, Circle, so the compiler reports the next case")]
    [InlineData("Shape? shape", "Circle => 1, Square => 2, _ => 3", "name what it stands for, null, so the compiler reports the next case")]
    public void Findings_ForADiscardOverAClosedType_NameWhatItHides(string parameter, string arms, string fix)
    {
        var code = Shapes + "static class Sample { static int Run(" + parameter + ") => shape switch { " + arms + " }; }";

        Assert.Empty(Probe.Errors(code));
        var finding = Assert.Single(Probe.Findings(code));
        Assert.Equal("_ hides the next case of Shape", finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Fact]
    public void Findings_ForADiscardOverAUnion_NameWhatItHides()
    {
        const string Code = "sealed record Ok; sealed record Failed; union Outcome(Ok, Failed); static class Sample { static int Run(Outcome outcome) => outcome switch { Ok => 1, _ => 2 }; }";

        Assert.Empty(Probe.Errors(Code));
        var finding = Assert.Single(Probe.Findings(Code));
        Assert.Equal("_ hides the next case of Outcome", finding.Measured);
        Assert.Equal("name what it stands for, Failed, so the compiler reports the next case", finding.Fix);
    }

    [Fact]
    public void Findings_ForADefaultLabelOverAClosedType_SayOnlyAnExpressionIsChecked()
    {
        const string Code = Shapes + "static class Sample { static int Run(Shape shape) { switch (shape) { case Circle: return 1; default: return 2; } } }";

        Assert.Empty(Probe.Errors(Code));
        var finding = Assert.Single(Probe.Findings(Code));
        Assert.Equal("default hides the next case of Shape", finding.Measured);
        Assert.Equal("name what it stands for, Square; only a switch expression without a catch-all reports a missing case", finding.Fix);
    }

    [Theory]
    [InlineData("static int Run(object value) => value switch { 1 => 1, _ => 2 };")]
    [InlineData("static int Run(System.DayOfWeek day) => day switch { System.DayOfWeek.Monday => 1, _ => 2 };")]
    [InlineData("static int Run(Shape shape) => shape switch { Circle => 1, Square => 2 };")]
    [InlineData("static int Run(Shape shape) => shape switch { Circle => 1, _ when shape.GetHashCode() > 0 => 2, Square => 3 };")]
    [InlineData("static void Run(Shape shape) { switch (shape) { case Circle: break; case Square: break; } }")]
    public void Findings_ForASwitchThatHidesNoCase_StaysSilent(string member)
    {
        var code = Shapes + "static class Sample { " + member + " }";

        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    [Theory]
    [InlineData("sealed class Outcome { public OutcomeKind Kind { get; init; } public string? Value { get; init; } public string? Error { get; init; } }", "Outcome pairs Kind with the nullable Value, Error")]
    [InlineData("sealed record Outcome(OutcomeKind Type, int? Value, string? Error);", "Outcome pairs Type with the nullable Value, Error")]
    public void Findings_ForAKindBesideNullableMembers_OfferOneCaseEach(string code, string measured)
    {
        Assert.Empty(Probe.Errors(Kinds + code));
        var finding = Assert.Single(Probe.Findings(Kinds + code));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal("write closed record Outcome with one sealed record for each OutcomeKind (Ok, Failed), or a union", finding.Fix);
    }

    [Theory]
    [InlineData("sealed record Outcome(OutcomeKind Kind, string? Value, string Error);")]
    [InlineData("sealed record Outcome(OutcomeKind Kind, int Id, string? Value, string? Error);")]
    [InlineData("sealed record Outcome(OutcomeKind Category, string? Value, string? Error);")]
    [InlineData("sealed record Moment(System.DateTimeKind Kind, string? Value, string? Error);")]
    [InlineData("sealed record Outcome(string Kind, string? Value, string? Error);")]
    [InlineData("sealed class Outcome { public OutcomeKind Kind { get; init; } public string? Value => null; public string? Error => null; }")]
    [InlineData("[System.Runtime.Serialization.DataContract] sealed class Outcome { public OutcomeKind Kind { get; init; } public string? Value { get; init; } public string? Error { get; init; } }")]
    [InlineData("sealed class Outcome { public OutcomeKind Kind { get; init; } [System.Text.Json.Serialization.JsonPropertyName(\"v\")] public string? Value { get; init; } public string? Error { get; init; } }")]
    public void Findings_ForAKindThatSelectsNothing_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(Kinds + code));
        Assert.Empty(Probe.Measured(Kinds + code));
    }
}
