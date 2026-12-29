using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CatchAllRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.CatchAll);

    [Theory]
    [InlineData("catch (Exception) { Work(); }", "catch (Exception) handles every failure, bugs included")]
    [InlineData("catch { Work(); }", "catch handles every failure, bugs included")]
    [InlineData("catch (Exception error) { Console.WriteLine(error); }", "catch (Exception) handles every failure, bugs included")]
    [InlineData("catch (Exception error) { _ = error.ToString(); }", "catch (Exception) handles every failure, bugs included")]
    [InlineData("catch (Exception error) { if (Equals(last, error)) Work(); }", "catch (Exception) handles every failure, bugs included")]
    public void Findings_ForAnUnfilteredCatch_NamesIt(string clause, string measured)
    {
        var finding = Assert.Single(Probe.Findings(Class(clause)));

        Assert.Empty(Probe.Errors(Class(clause)));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal("catch the types this block can handle, or add a when filter that names them", finding.Fix);
    }

    [Theory]
    [InlineData("catch (InvalidOperationException) { Work(); }")]
    [InlineData("catch (Exception error) when (error is TimeoutException) { Work(); }")]
    [InlineData("catch (Exception) { Work(); throw; }")]
    [InlineData("catch (Exception error) { throw new InvalidOperationException(\"x\", error); }")]
    [InlineData("catch (Exception error) { source.TrySetException(error); }")]
    [InlineData("catch (Exception) { }")]
    [InlineData("catch (Exception error) { last = error; }")]
    [InlineData("catch (Exception error) { failures.Add(error); }")]
    [InlineData("catch (Exception error) { failed?.Invoke(error); }")]
    public void Findings_ForACatchThatPassesTheFailureOn_StaysSilent(string clause)
    {
        Assert.Empty(Probe.Errors(Class(clause)));
        Assert.Empty(Probe.Measured(Class(clause)));
    }

    [Fact]
    public void Rule_WithNoSettings_IsOff() => Assert.True(PolicyRules.Of(PolicyRule.CatchAll) is { OptIn: true, Action: PolicyAction.Off });

    [Theory]
    [InlineData("object Load() { try { return 1; } catch (Exception error) { return Tuple.Create(error); } }")]
    [InlineData("event Action? Done; void Finish() { try { Done?.Invoke(); } catch (Exception error) { Console.WriteLine(error); } }")]
    public void Findings_ForAFailureTheCallerGets_StaysSilent(string member)
    {
        var code = "using System; class Sample { " + member + " }";

        Assert.Empty(Probe.Errors(code));
        Assert.Empty(Probe.Measured(code));
    }

    private static string Class(string clause) =>
        "using System; class Sample { readonly System.Collections.Generic.List<Exception> failures = new(); Exception? last; Action<Exception>? failed = null; readonly System.Threading.Tasks.TaskCompletionSource source = new(); void Work() { } void Run() { try { Work(); } " + clause + " } }";
}
