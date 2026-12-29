using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class TestStrengthRuleTests
{
    private const string DeleteTheTry = "delete the try, an exception fails the test by itself";

    private const string ComputeFirst = "assert on a value the test computed, or delete the call";

    private const string CompareOther = "compare the computed value with the expected one";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.TestStrength) { Others = TestLibraryStubs.Tests };

    [Theory]
    [InlineData("[Fact] public async Task Runs() { Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask); await Task.Yield(); }", "nothing awaits Assert.ThrowsAsync<InvalidOperationException>, so what it finds is lost", "await Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask)")]
    [InlineData("[Fact] public void Runs() { Func<Task> act = () => Task.CompletedTask; act.Should().ThrowAsync<InvalidOperationException>().WithMessage(\"late\"); }", "nothing awaits act.Should().ThrowAsync<InvalidOperationException>().WithMessage, so what it finds is lost", "make Runs async and await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(\"late\")")]
    [InlineData("[Fact] public void Runs() { Func<Task> act = () => Task.CompletedTask; act.Should().ThrowAsync<InvalidOperationException>(); Assert.Equal(1, 2); }", "nothing awaits act.Should().ThrowAsync<InvalidOperationException>, so what it finds is lost", "make Runs async and await act.Should().ThrowAsync<InvalidOperationException>()")]
    [InlineData("[Fact] public void Runs() { _ = Record.ExceptionAsync(() => Task.CompletedTask); }", "nothing awaits Record.ExceptionAsync, so what it finds is lost", "make Runs async and await Record.ExceptionAsync(() => Task.CompletedTask)")]
    [InlineData("[Fact] public void Runs() { var total = 4; total.Should(); }", "total.Should() checks nothing by itself", "total.Should().Be(expected)")]
    [InlineData("[Fact] public void Runs() { Record.Exception(() => Console.WriteLine()); }", "the exception Record.Exception returns is dropped, so the test passes whatever is thrown", "Assert.Null(Record.Exception(() => Console.WriteLine()))")]
    [InlineData("[Fact] public async Task Runs() { await Record.ExceptionAsync(() => Task.CompletedTask); }", "the exception Record.ExceptionAsync returns is dropped, so the test passes whatever is thrown", "Assert.Null(await Record.ExceptionAsync(() => Task.CompletedTask))")]
    [InlineData("[Fact] public void Runs() => Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask);", "nothing awaits Assert.ThrowsAsync<InvalidOperationException>, so what it finds is lost", "make Runs async and await Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask)")]
    [InlineData("[Fact] public void Runs() => Record.Exception(() => Console.WriteLine());", "the exception Record.Exception returns is dropped, so the test passes whatever is thrown", "Assert.Null(Record.Exception(() => Console.WriteLine()))")]
    [InlineData("[Fact] public async Task Runs() => await Record.ExceptionAsync(() => Task.CompletedTask);", "the exception Record.ExceptionAsync returns is dropped, so the test passes whatever is thrown", "Assert.Null(await Record.ExceptionAsync(() => Task.CompletedTask))")]
    public void Findings_ForAnAssertionNobodyReads_SayHow(string member, string measured, string fix) => AssertFinding(Xunit(member), measured, fix);

    [Theory]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch (Exception) { } }", "a catch swallows the failure of Assert.Equal, so it cannot fail the test", DeleteTheTry)]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch { Console.WriteLine(\"late\"); } }", "a catch swallows the failure of Assert.Equal, so it cannot fail the test", DeleteTheTry)]
    [InlineData("[Fact] public void Runs() { var total = 4; try { total.Should().Be(5); } catch (Exception error) { Console.WriteLine(error.Message); } }", "a catch swallows the failure of total.Should().Be, so it cannot fail the test", DeleteTheTry)]
    [InlineData("[Fact] public void Runs() { try { Console.Clear(); Assert.Fail(\"late\"); } catch (Exception) { } }", "a catch swallows the failure of Assert.Fail, so it cannot fail the test", "assert the exception with the Throws method of the framework instead of the try")]
    [InlineData("[Fact] public void Runs() { Assert.True(true); }", "Assert.True(true) can never fail", ComputeFirst)]
    [InlineData("[Fact] public void Runs() { Assert.Equal(1, 1); }", "Assert.Equal(1, 1) compares 1 with itself", CompareOther)]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); Assert.Equal(total, total); }", "Assert.Equal(total, total) compares total with itself", CompareOther)]
    public void Findings_ForAnAssertionThatCannotFail_NameIt(string member, string measured, string fix) => AssertFinding(Xunit(member), measured, fix);

    [Theory]
    [InlineData("[TestMethod] public void Runs() { _ = Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Task.CompletedTask); }", "nothing awaits Assert.ThrowsExactlyAsync<InvalidOperationException>, so what it finds is lost", "make Runs async and await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Task.CompletedTask)")]
    [InlineData("[TestMethod] public void Runs() { Assert.IsTrue(true); }", "Assert.IsTrue(true) can never fail", ComputeFirst)]
    public void Findings_ForMSTest_AreTheSame(string member, string measured, string fix) => AssertFinding(MSTest(member), measured, fix);

    [Theory]
    [InlineData("[Fact] public async Task Runs() { await Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask); }")]
    [InlineData("[Fact] public Task Runs() { return Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask); }")]
    [InlineData("[Fact] public async Task Runs() { var thrown = Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask); await thrown; }")]
    [InlineData("static Task ThrowsAsync() => Task.CompletedTask; public void Runs() { ThrowsAsync(); }")]
    [InlineData("[Fact] public void Runs() { var total = 4; total.Should().Be(4); }")]
    [InlineData("sealed class Rule { public Rule Should() => this; } public void Runs() { var rule = new Rule(); rule.Should(); }")]
    [InlineData("[Fact] public void Runs() { var thrown = Record.Exception(() => Console.WriteLine()); Assert.Null(thrown); }")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); Record.Exception(() => Console.WriteLine()); Assert.Equal(4, total); }")]
    [InlineData("[Fact] public Task Runs() => Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask);")]
    public void Findings_ForAnAssertionThatIsRead_AreNone(string member) => AssertSilent(Xunit(member));

    [Theory]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch (InvalidOperationException) { } }")]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch (Exception) { throw; } }")]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch (Exception error) { Assert.Null(error); } }")]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); } catch (Exception error) when (error is IOException) { } }")]
    [InlineData("[Fact] public void Runs() { for (var at = 0; at < 4; at++) { try { Assert.Equal(1, 2); break; } catch (Exception) { } } }")]
    [InlineData("[Fact] public void Runs() { try { Assert.Equal(1, 2); return; } catch (Exception) { } Assert.Fail(\"late\"); }")]
    [InlineData("[Fact] public void Runs() { var isEqual = false; try { Assert.Equal(1, 2); isEqual = true; } catch (Exception) { } Assert.True(isEqual); }")]
    [InlineData("[Fact] public void Runs() { try { Console.Clear(); } catch (Exception) { } Assert.Equal(1, 2); }")]
    [InlineData("[Fact] public void Runs() { Assert.Equal(Guid.NewGuid(), Guid.NewGuid()); }")]
    [InlineData("sealed record Point(int X); [Fact] public void Runs() { var point = new Point(4); Assert.Equal(point, point); }")]
    [InlineData("static object Shared => new(); [Fact] public void Runs() { Assert.Same(Shared, Shared); }")]
    [InlineData("[Fact] public void Runs() { var name = \"a\"; Assert.Equal(name, name, StringComparer.Ordinal); }")]
    [InlineData("[Fact] public void Runs() { var total = 4; Assert.True(total > 3); }")]
    [InlineData("static class Flags { public static void True(bool value) { } } public void Runs() { Flags.True(true); }")]
    public void Findings_ForAnAssertionThatCanFail_AreNone(string member) => AssertSilent(Xunit(member));

    [Theory]
    [InlineData("[Fact] public void Runs() { }", "Runs is empty, so it always passes", "write the check, or delete the test")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); }", "Runs checks nothing: total is computed and never tested", "Assert.Equal(expected, total)")]
    [InlineData("[Theory] public void Runs() { var total = Math.Abs(-4); Console.WriteLine(total); }", "Runs checks nothing: total is computed and never tested", "Assert.Equal(expected, total)")]
    [InlineData("[Fact] public async Task Runs() { var total = await Task.FromResult(4); }", "Runs checks nothing: total is computed and never tested", "Assert.Equal(expected, total)")]
    [InlineData("[Fact] public void Runs() { var store = new Mock<Shop.IStore>(); store.Setup(item => item.Save()); store.Object.Save(); store.Verify(); }", "store.Verify() checks only setups marked Verifiable, and store has none", "store.VerifyAll(), or pass the expected call to Verify")]
    [InlineData("private readonly Mock<Shop.IStore> store = new(); [Fact] public void Runs() { store.Object.Save(); store.Verify(); }", "store.Verify() checks only setups marked Verifiable, and store has none", "store.VerifyAll(), or pass the expected call to Verify")]
    public void Findings_ForATestThatChecksNothing_Warn(string member, string measured, string fix) => AssertWarning(Xunit(member), measured, fix);

    [Fact]
    public void Findings_ForATestThatChecksNothing_NameTheAssertionOfItsFramework()
    {
        AssertWarning(MSTest("[TestMethod] public void Runs() { var total = Math.Abs(-4); }"), "Runs checks nothing: total is computed and never tested", "Assert.AreEqual(expected, total)");
        AssertWarning(NUnit("[Test] public void Runs() { var total = Math.Abs(-4); }"), "Runs checks nothing: total is computed and never tested", "Assert.That(total, Is.EqualTo(expected))");
    }

    [Theory]
    [InlineData("public void Runs() { var total = Math.Abs(-4); }")]
    [InlineData("[Fact] public void Runs_DoesNotThrow() { var total = Math.Abs(-4); }")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); /* must not throw */ }")]
    [InlineData("[Fact(Skip = \"slow\")] public void Runs() { }")]
    [InlineData("[Fact] public void Runs() { _ = Math.Abs(-4); }")]
    [InlineData("[Fact] public void Runs() { using var file = File.OpenRead(\"a\"); }")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); Compare(total); } static void Compare(int total) { }")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); Look(); } static void Look() => Deeper(); static void Deeper() { if (Environment.TickCount < 0) throw new InvalidOperationException(); }")]
    [InlineData("[Fact] public void Runs() { var total = Math.Abs(-4); } public void Dispose() { Assert.Null(null); }")]
    [InlineData("private readonly Mock<Shop.IStore> store = new(MockBehavior.Strict); [Fact] public void Runs() { var saved = store.Object.ToString(); }")]
    [InlineData("[Fact] public void Runs() { var store = new Mock<Shop.IStore>(); store.Setup(item => item.Save()).Verifiable(); store.Verify(); }")]
    [InlineData("[Fact] public void Runs() { var store = new Mock<Shop.IStore>(); Prepare(store); store.Verify(); } static void Prepare(Mock<Shop.IStore> store) { }")]
    [InlineData("[Fact] public void Runs() { var store = Made(); store.Verify(); } static Mock<Shop.IStore> Made() => new();")]
    [InlineData("[Fact] public void Runs() { var store = new Mock<Shop.IStore>(); store.Verify(item => item.Save()); store.VerifyAll(); }")]
    public void Findings_ForATestThatChecksElsewhere_AreNone(string member) => AssertSilent(Xunit(member));

    [Theory]
    [InlineData("[Test] public void Runs() { Assert.ThrowsAsync<InvalidOperationException>(() => Task.CompletedTask); }")]
    [InlineData("[Test] public void Runs() { try { Assert.AreEqual(1, 2); } catch (Exception) { } }")]
    [InlineData("[TestCase(4, ExpectedResult = 4)] public int Runs(int value) { var total = Math.Abs(value); return value; }")]
    [InlineData("[Test] public void Runs() { var total = Math.Abs(-4); } [TearDown] public void Close() { Assert.AreEqual(1, 2); }")]
    public void Findings_ForNUnitWhichRecordsFailures_AreNone(string member) => AssertSilent(NUnit(member));

    [Fact]
    public void Findings_ForAnExpectedException_AreNone() =>
        AssertSilent(MSTest("[TestMethod, ExpectedException(typeof(FormatException))] public void Runs() { var total = int.Parse(\"a\"); }"));

    private static void AssertFinding(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertWarning(string source, string measured, string fix)
    {
        var refusing = Probe with { Policy = """{"policy":{"rules":{"testStrength":{"action":"reject"}}}}""" };

        Assert.Empty(refusing.Errors(source));

        var finding = Assert.Single(refusing.Findings(source));

        Assert.Equal((measured, fix, PolicyAction.Warn), (finding.Measured, finding.Fix, finding.Action));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Xunit(string member) => Sample("using Xunit; ", member);

    private static string NUnit(string member) => Sample("using NUnit.Framework; ", member);

    private static string MSTest(string member) => Sample("using Microsoft.VisualStudio.TestTools.UnitTesting; ", member);

    private static string Sample(string framework, string member) => TestLibraryStubs.Usings + framework + "public sealed class Samples { " + member + " }\n";
}
