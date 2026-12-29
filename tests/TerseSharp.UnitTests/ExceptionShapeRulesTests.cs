using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ExceptionShapeRulesTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.ExceptionShape);

    [Theory]
    [InlineData("void Run() { try { Work(); } catch { } }", "an empty catch hides every failure")]
    [InlineData("void Run() { try { Work(); } catch { ; } }", "an empty catch hides every failure")]
    [InlineData("void Run() { try { Work(); } catch (Exception) { } }", "an empty catch (Exception) hides every failure")]
    [InlineData("void Run() { try { Work(); } catch (System.Exception) { /* fine */ } }", "an empty catch (Exception) hides every failure")]
    [InlineData("void Run() { try { Work(); } catch (NullReferenceException) { Work(); } }", "catches NullReferenceException")]
    [InlineData("void Run() { new InvalidOperationException(\"x\"); }", "creates InvalidOperationException and never throws it")]
    [InlineData("void Run() => new InvalidOperationException(\"x\");", "creates InvalidOperationException and never throws it")]
    [InlineData("void Run() => throw new Exception(\"x\");", "throws Exception, which no caller can catch on its own")]
    [InlineData("void Run() { throw new(\"x\"); }", "throws Exception, which no caller can catch on its own")]
    [InlineData("void Run() { throw new SystemException(\"x\"); }", "throws SystemException, which no caller can catch on its own")]
    [InlineData("void Run() { throw new NullReferenceException(); }", "throws NullReferenceException, which no caller can catch on its own")]
    public void Findings_ForAnExceptionThatHides_NamesIt(string member, string measured) => AssertFound(member, measured);

    [Theory]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException(error.Message); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException) { throw new InvalidOperationException(\"x\"); } }")]
    [InlineData("void Run() { try { Work(); } catch { throw new InvalidOperationException(); } }")]
    [InlineData("int Run(bool good) { try { return 1; } catch (IOException) { return good ? 2 : throw new InvalidOperationException(\"x\"); } }")]
    public void Findings_ForALostCause_NamesIt(string member) =>
        AssertFound(member, "throws InvalidOperationException without the exception it caught");

    [Theory]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { throw new InvalidOperationException(\"x\", error); } }", "catch (Exception) wraps the cancellation of token")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { logger.LogError(error); } }", "catch (Exception) logs the cancellation of token")]
    [InlineData("async Task Run(CancellationToken token) { for (var i = 0; i < 3; i++) { try { await Task.Delay(1, token); } catch { i++; } } }", "catch continues the loop after the cancellation of token")]
    [InlineData("void Run(CancellationToken token) { try { token.ThrowIfCancellationRequested(); } catch (Exception error) { logger.LogError(error); } }", "catch (Exception) logs the cancellation of token")]
    public void Findings_ForACaughtCancellation_NamesTheToken(string member, string measured) => AssertFound(member, measured);

    [Theory]
    [InlineData("void Run() { try { Work(); } catch (FileNotFoundException) { } }")]
    [InlineData("void Run(bool ready) { try { Work(); } catch (Exception) when (ready) { } }")]
    [InlineData("void Run(bool ready) { try { Work(); } catch when (ready) { } }")]
    [InlineData("void Run() { try { Work(); } catch (Exception) { Work(); } }")]
    [InlineData("void Run() { new Logger(); }")]
    [InlineData("void Run() { var error = new InvalidOperationException(\"x\"); throw error; }")]
    [InlineData("sealed class Exception : System.Exception { } void Run() { throw new Exception(); }")]
    public void Findings_ForAShapeThatKeepsTheCause_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException(\"x\", error); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException(\"x\", error.InnerException); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException($\"{error}\"); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException(error.ToString()); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { var inner = error.GetBaseException(); throw new InvalidOperationException(\"x\", inner); } }")]
    [InlineData("sealed class Plain : Exception { public Plain(string text) { } } void Run() { try { Work(); } catch (IOException) { throw new Plain(\"x\"); } }")]
    [InlineData("void Run(int value) { try { Work(); } catch (IOException) { throw new ArgumentOutOfRangeException(nameof(value), value, \"x\"); } }")]
    [InlineData("void Run(CancellationToken token) { try { Work(); } catch (IOException) { throw new OperationCanceledException(token); } }")]
    [InlineData("void Run() { try { Work(); } catch (IOException) { Func<int> later = () => throw new InvalidOperationException(\"x\"); later(); } }")]
    public void Findings_ForACauseThatTravels_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (OperationCanceledException) { throw; } catch (Exception error) { logger.LogError(error); } }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) when (error is not OperationCanceledException) { logger.LogError(error); } }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { logger.LogError(error); throw; } }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { if (error is not OperationCanceledException) logger.LogError(error); } }")]
    [InlineData("async Task Run(CancellationToken token) { while (!token.IsCancellationRequested) { try { await Task.Delay(1, token); } catch (Exception error) { logger.LogError(error); } } }")]
    [InlineData("async Task Run(CancellationToken token) { while (true) { try { await Task.Delay(1, token); } catch (Exception) { await Task.Delay(9, token); } } }")]
    [InlineData("void Run(CancellationToken token) { try { if (token.IsCancellationRequested) return; Work(); } catch (Exception error) { logger.LogError(error); } }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { logger.LogError(error); } token.ThrowIfCancellationRequested(); }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { Keep(error); } } void Keep(Exception error) { }")]
    [InlineData("async Task Run() { try { await Task.Delay(1); } catch (Exception error) { logger.LogError(error); } }")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) when (error is OperationCanceledException || error is TimeoutException) { Work(); } catch (Exception error) { logger.LogError(error); } }")]
    public void Findings_ForACancellationThatGetsOut_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Run() { try { Work(); } catch { } }", "catch the type this try expects, or log the exception and rethrow it")]
    [InlineData("void Run() { try { Work(); } catch (NullReferenceException) { Work(); } }", "test the value for null before the call that fails")]
    [InlineData("void Run() { new InvalidOperationException(\"x\"); }", "throw new InvalidOperationException(\"x\")")]
    [InlineData("void Run() { throw new SystemException(\"x\"); }", "throw a type that names the failure, such as InvalidOperationException")]
    [InlineData("void Run() { throw new NullReferenceException(); }", "throw ArgumentNullException for a missing argument, else InvalidOperationException")]
    [InlineData("void Run() { try { Work(); } catch (IOException error) { throw new InvalidOperationException(error.Message); } }", "pass error to InvalidOperationException(string?, Exception?)")]
    [InlineData("void Run() { try { Work(); } catch (IOException) { throw new InvalidOperationException(\"x\"); } }", "name the caught exception and pass it to InvalidOperationException(string?, Exception?)")]
    [InlineData("async Task Run(CancellationToken token) { try { await Task.Delay(1, token); } catch (Exception error) { logger.LogError(error); } }", "catch (Exception error) when (error is not OperationCanceledException || !token.IsCancellationRequested)")]
    public void Findings_ForEachShape_CarryTheReplacement(string member, string fix) =>
        Assert.Equal([fix], Probe.Findings(Class(member)).Select(static finding => finding.Fix));

    [Fact]
    public void Findings_BeforeNegatedPatterns_OfferTheOlderFilter()
    {
        var older = Probe with { Language = LanguageVersion.CSharp7_3 };
        var code = "class Sample { void Run(System.Threading.CancellationToken token) { try { token.ThrowIfCancellationRequested(); } catch (System.Exception) { throw new System.InvalidOperationException(\"x\", null); } } }";

        Assert.Contains("catch (Exception error) when (!(error is OperationCanceledException) || !token.IsCancellationRequested)", older.Findings(code).Select(static finding => finding.Fix));
    }

    private static void AssertFound(string member, string measured)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal([measured], Probe.Measured(Class(member)));
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.IO; using System.Threading; using System.Threading.Tasks; sealed class Logger { public void LogError(System.Exception error) { } } class Sample { readonly Logger logger = new(); void Work() { } " + member + " }";
}
