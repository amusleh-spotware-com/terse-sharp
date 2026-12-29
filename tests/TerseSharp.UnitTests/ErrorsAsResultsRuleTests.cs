using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ErrorsAsResultsRuleTests
{
    private const string Types = "using System; using System.IO; using System.Threading.Tasks; class Rejected : Exception { } class Result { public bool Ok; public int Value => 1; public static Result Fail() => new(); public Result Tap() => this; } ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ErrorsAsResults);

    private static readonly CodeRuleProbe Configured = Probe with { Policy = """{"policy":{"rules":{"errorsAsResults":{"resultTypes":["Result"]}}}}""" };

    private static readonly CodeRuleProbe Bounded = Probe with { Path = "Domain/Order.cs", Policy = """{"policy":{"rules":{"errorsAsResults":{"boundaryPaths":["Api/**"]}}}}""" };

    [Theory]
    [InlineData("class Sample { void Submit() { throw new Rejected(); } }")]
    [InlineData("class Sample { int Submit(bool good) => good ? 1 : throw new Rejected(); }")]
    [InlineData("interface IDesk { void Submit(); } class Sample : IDesk { public void Submit() => throw new Rejected(); }")]
    public void Findings_ForAThrownOutcome_NamesTheMethod(string code)
    {
        Assert.Empty(Probe.Errors(Types + code));
        Assert.Equal(["Submit throws Rejected, which its signature does not say"], Probe.Measured(Types + code));
    }

    [Theory]
    [InlineData("class Sample { void Submit(string name) { throw new ArgumentException(\"x\", nameof(name)); } }")]
    [InlineData("class Sample { void Submit() { throw new InvalidOperationException(\"x\"); } }")]
    [InlineData("class Sample { void Submit() { throw new FileNotFoundException(\"x\"); } }")]
    [InlineData("class Broken : InvalidOperationException { } class Sample { void Submit() { throw new Broken(); } }")]
    [InlineData("class Stopped : OperationCanceledException { } class Sample { void Submit() { throw new Stopped(); } }")]
    [InlineData("class Sample { public Sample(bool good) { if (!good) throw new Rejected(); } }")]
    [InlineData("class Sample { public override string ToString() => throw new Rejected(); }")]
    [InlineData("class Sample : IDisposable { public void Dispose() => throw new Rejected(); }")]
    [InlineData("class Sample { int Size => throw new Rejected(); }")]
    [InlineData("class Sample { Func<int> Later() => () => throw new Rejected(); }")]
    [InlineData("class Sample { void Submit() { try { File.Delete(\"x\"); } catch (IOException) { throw new Rejected(); } } }")]
    [InlineData("class Sample { void Submit() { try { File.Delete(\"x\"); } catch (IOException) { throw; } } }")]
    [InlineData("class Sample { Result Save() => new(); int Run() { Save(); return Save().Value; } }")]
    public void Findings_ForAThrowThatStaysLegal_StaysSilent(string code)
    {
        Assert.Empty(Probe.Errors(Types + code));
        Assert.Empty(Probe.Measured(Types + code));
    }

    [Theory]
    [InlineData(LanguageVersion.CSharp13, "return an abstract record SubmitResult with one sealed record for each outcome")]
    [InlineData(LanguageVersion.CSharp7_3, "return false from a Try method, or a type that holds the failure")]
    public void Findings_ForAnOlderLanguage_OfferAFormItCompiles(LanguageVersion language, string fix)
    {
        var older = Probe with { Language = language };

        Assert.Equal([fix], older.Findings("class Rejected : System.Exception { } class Sample { void SubmitAsync() { throw new Rejected(); } }").Select(static finding => finding.Fix));
    }

    [Fact]
    public void Findings_ForAControllerAction_OfferAStatusResult()
    {
        var web = Probe with { Others = ["namespace Microsoft.AspNetCore.Mvc { public abstract class ControllerBase { } }"] };
        var code = Types + "class Sample : Microsoft.AspNetCore.Mvc.ControllerBase { public object Submit() => throw new Rejected(); }";

        Assert.Empty(web.Errors(code));
        Assert.Equal(["return the status result for it, such as NotFound()"], web.Findings(code).Select(static finding => finding.Fix));
    }

    [Fact]
    public void Findings_WithAResultTypeNamed_OfferIt() => Assert.Equal(
        ["return a failed Result instead"],
        Configured.Findings(Types + "class Sample { void Submit() { throw new Rejected(); } }").Select(static finding => finding.Fix));

    [Theory]
    [InlineData("void Run() { Save(); }", "drops the Result that Save returns", "keep it and handle the failure: var result = Save()")]
    [InlineData("void Run() => Save();", "drops the Result that Save returns", "keep it and handle the failure: var result = Save()")]
    [InlineData("async Task Run() => await SaveAsync();", "drops the Result that SaveAsync returns", "keep it and handle the failure: var result = await SaveAsync()")]
    [InlineData("async Task Run() { await SaveAsync(); }", "drops the Result that SaveAsync returns", "keep it and handle the failure: var result = await SaveAsync()")]
    [InlineData("int Run() => Save().Value;", "reads Value of Save() without testing for success", "test it first, or match on it with a switch")]
    [InlineData("async Task<int> Run() => (await SaveAsync()).Value;", "reads Value of await SaveAsync() without testing for success", "test it first, or match on it with a switch")]
    [InlineData("int Run() { var saved = Save(); return saved.Value; }", "reads Value of saved without testing for success", "test it first, or match on it with a switch")]
    public void Findings_ForAResultNobodyTests_NamesIt(string member, string measured, string fix)
    {
        var finding = Assert.Single(Configured.Findings(Saver(member)));

        Assert.Empty(Configured.Errors(Saver(member)));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("void Run() { _ = Save(); }")]
    [InlineData("void Run() { Save().Tap(); }")]
    [InlineData("int Run() => Result.Fail().Value;")]
    [InlineData("int Run() { var saved = Save(); return saved.Ok ? saved.Value : 0; }")]
    [InlineData("int Run() => Save() is { Ok: true } saved ? saved.Value : 0;")]
    [InlineData("int Run(Result saved) => saved.Value;")]
    [InlineData("int Run(int? count) { Console.WriteLine(); return count.Value; }")]
    public void Findings_ForAResultThatIsTested_StaysSilent(string member)
    {
        Assert.Empty(Configured.Errors(Saver(member)));
        Assert.Empty(Configured.Measured(Saver(member)));
    }

    [Theory]
    [InlineData("catch (IOException) { return 0; }", "catches IOException outside boundaryPaths")]
    [InlineData("catch { return 0; }", "catches everything outside boundaryPaths")]
    public void Findings_ForACatchOutsideTheBoundary_NamesIt(string clause, string measured)
    {
        var finding = Assert.Single(Bounded.Findings(Reader(clause)));

        Assert.Empty(Bounded.Errors(Reader(clause)));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal("let it reach the boundary, or have the call that fails return a failure value", finding.Fix);
    }

    [Theory]
    [InlineData("catch (OperationCanceledException) { return 0; }")]
    [InlineData("catch (IOException) { Console.WriteLine(); throw; }")]
    [InlineData("finally { Console.WriteLine(); }")]
    public void Findings_ForAHandlerThatIsAlwaysLegal_StaysSilent(string clause)
    {
        Assert.Empty(Bounded.Errors(Reader(clause)));
        Assert.Empty(Bounded.Measured(Reader(clause)));
    }

    [Fact]
    public void Findings_ForACatchWithNoBoundaryNamed_StaysSilent() => Assert.Empty(Probe.Measured(Reader("catch (IOException) { return 0; }")));

    [Fact]
    public void Findings_InsideTheBoundary_AskForOneExpression()
    {
        var boundary = Bounded with { Path = "Api/Orders/Handler.cs" };
        var finding = Assert.Single(boundary.Findings(Reader("catch (IOException) { Console.WriteLine(); return 0; }")));

        Assert.Equal("a boundary catch of 2 statements", finding.Measured);
        Assert.Equal("map the exception to a failure in one expression, such as return Failure.From(error)", finding.Fix);
        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Empty(boundary.Measured(Reader("catch (IOException) { return 0; }")));
    }

    private static string Saver(string member) =>
        Types + "class Sample { Result Save() => new(); Task<Result> SaveAsync() => Task.FromResult(new Result()); " + member + " }";

    private static string Reader(string clause) =>
        Types + "class Sample { int Run() { try { return File.ReadAllBytes(\"x\").Length; } " + clause + " } }";
}
