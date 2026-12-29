using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ExceptionFlowRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.ExceptionFlow);

    [Theory]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch (FormatException) { return 0; } }", "calls int.Parse in a try that catches its failure", "use int.TryParse(text, out var value)")]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch { return 0; } }", "calls int.Parse in a try that catches its failure", "use int.TryParse(text, out var value)")]
    [InlineData("int Run(string text) { try { return int.Parse(text, System.Globalization.NumberStyles.Integer); } catch (FormatException) { return 0; } }", "calls int.Parse in a try that catches its failure", "use int.TryParse, which answers false instead")]
    [InlineData("DayOfWeek Run(string text) { try { Work(); return Enum.Parse<DayOfWeek>(text); } catch (FormatException) { return default; } }", "calls Enum.Parse<DayOfWeek> in a try that catches its failure", "use Enum.TryParse<DayOfWeek>(text, out var value)")]
    [InlineData("int Run(Dictionary<string, int> map, string key) { try { return map[key]; } catch (KeyNotFoundException) { return 0; } }", "reads map[key] in a try that catches the missing key", "use map.TryGetValue(key, out var value)")]
    [InlineData("int Run(IReadOnlyDictionary<string, int> map, string key) { try { return map[key]; } catch (Exception) { return 0; } }", "reads map[key] in a try that catches the missing key", "use map.TryGetValue(key, out var value)")]
    public void Findings_ForAFailureWithATryForm_OfferIt(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (InvalidDataException) { return 0; } }", "throws InvalidDataException and catches it in the same method")]
    [InlineData("int Run(bool bad) { try { return bad ? throw new FileNotFoundException() : 1; } catch (IOException) { return 0; } }", "throws FileNotFoundException and catches it in the same method")]
    [InlineData("int Run(bool bad) { try { try { if (bad) throw new InvalidDataException(); return 1; } catch (IOException) { return 2; } } catch (InvalidDataException) { return 0; } }", "throws InvalidDataException and catches it in the same method")]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (InvalidDataException error) { Keep(error.Message); return 0; } }", "throws InvalidDataException and catches it in the same method")]
    public void Findings_ForAThrowCaughtInPlace_NamesIt(string member, string measured) =>
        AssertFound(member, measured, "do here what the catch block does, with a return or a branch");

    [Theory]
    [InlineData("string? Run(string path) { try { return File.ReadAllText(path); } catch { return null; } }", "null", "File.ReadAllText")]
    [InlineData("bool Run(string path) { try { File.Delete(path); return true; } catch (Exception) { return false; } }", "false", "File.Delete")]
    [InlineData("int Run(string path) { try { var text = File.ReadAllText(path); return text.Length; } catch { return -1; } }", "-1", "File.ReadAllText")]
    [InlineData("string[] Run(string path) { try { return File.ReadAllLines(path); } catch { return []; } }", "[]", "File.ReadAllLines")]
    [InlineData("async Task<string> Run(string path) { try { return await File.ReadAllTextAsync(path).ConfigureAwait(false); } catch { return string.Empty; } }", "string.Empty", "File.ReadAllTextAsync")]
    public void Findings_ForACallWhoseEveryFailureIsOneValue_NamesIt(string member, string answer, string called) => AssertFound(
        member,
        "answers " + answer + " for every failure of " + called,
        "catch only the exceptions " + called + " is expected to throw, and let a bug through");

    [Theory]
    [InlineData("int Run(string path) { var reader = new StreamReader(path); try { return reader.Read(); } finally { reader.Dispose(); } }", "using var reader = new StreamReader(path);")]
    [InlineData("int Run(string path) { StreamReader reader = new StreamReader(path); try { return reader.Read(); } finally { if (reader != null) { reader.Dispose(); } } }", "using StreamReader reader = new StreamReader(path);")]
    [InlineData("void Run(string path) { var reader = new StreamReader(path); try { reader.Read(); } finally { reader?.Dispose(); } Work(); }", "using (var reader = new StreamReader(path)) { ... }")]
    [InlineData("async Task Run(string path) { var reader = File.OpenRead(path); try { reader.ReadByte(); } finally { await reader.DisposeAsync(); } }", "await using var reader = File.OpenRead(path);")]
    public void Findings_ForAFinallyThatOnlyDisposes_OfferUsing(string member, string fix) =>
        AssertFound(member, "a try and finally only to dispose reader", fix);

    [Fact]
    public void Findings_BeforeUsingDeclarations_OfferTheUsingStatement()
    {
        var older = Probe with { Language = LanguageVersion.CSharp7_3 };
        var code = "class Sample { void Run() { var stream = new System.IO.MemoryStream(); try { stream.ReadByte(); } finally { stream.Dispose(); } } }";

        Assert.Equal(["using (var stream = new System.IO.MemoryStream()) { ... }"], older.Findings(code).Select(static finding => finding.Fix));
    }

    [Theory]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch (FormatException) { throw; } }")]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch (FormatException) {\n#if DEBUG\nthrow;\n#else\nreturn 0;\n#endif\n} }")]
    [InlineData("int Run(string path) { try { return File.ReadAllText(path).Length; } catch {\n#if DEBUG\nthrow;\n#else\nreturn 0;\n#endif\n} }")]
    [InlineData("void Run(string path) { var reader = File.OpenRead(path); try { reader.ReadByte(); } finally {\n#if MODERN\nreader.Close();\n#else\nreader.Dispose();\n#endif\n} }")]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (InvalidDataException error) { Keep(error); return 0; } }")]
    public void Findings_ForAFormTheBuildOrTheCallerNeeds_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(string text) => int.Parse(text);")]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch (IOException) { return 0; } }")]
    [InlineData("int Run(string text) { try { return int.Parse(text); } catch (FormatException error) { Keep(error); return 0; } }")]
    [InlineData("int Run(string text, bool ready) { try { return int.Parse(text); } catch (FormatException) when (ready) { return 0; } }")]
    [InlineData("int Run(string path) { try { return int.Parse(File.ReadAllText(path)); } catch { return 0; } }")]
    [InlineData("static class Code { public static int Parse(string text) => 1; } int Run(string text) { try { return Code.Parse(text); } catch (FormatException) { return 0; } }")]
    [InlineData("static class Code { public static int Parse(string text) => 1; public static bool TryParse(string text, out int value) { try { value = Code.Parse(text); return true; } catch (FormatException) { value = 0; return false; } } }")]
    [InlineData("void Run(Dictionary<string, int> map, string key) { try { map[key] = 1; } catch (KeyNotFoundException) { Work(); } }")]
    [InlineData("int Run(int[] values) { try { return values[0]; } catch { return 0; } }")]
    public void Findings_ForAFailureWithNoTryForm_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (Exception error) { Keep(error); return 0; } }")]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (InvalidDataException) when (bad) { return 0; } }")]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (InvalidDataException) { Work(); throw; } }")]
    [InlineData("int Run(bool bad) { try { if (bad) throw new InvalidDataException(); return 1; } catch (FormatException) { return 0; } }")]
    [InlineData("int Run() { try { Func<int> later = () => throw new InvalidDataException(); return 1; } catch (InvalidDataException) { return 0; } }")]
    [InlineData("int Run() { try { return 1; } catch (InvalidDataException) { throw new InvalidDataException(); } }")]
    public void Findings_ForAThrowThatLeavesTheMethod_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("string? Run(string path) { try { return File.ReadAllText(path); } catch (IOException) { return null; } }")]
    [InlineData("string? Run(string path, bool ready) { try { return File.ReadAllText(path); } catch when (ready) { return null; } }")]
    [InlineData("string Run(string path) { try { return File.ReadAllText(path).Trim(); } catch { return \"\"; } }")]
    [InlineData("string Run(string path) { try { return File.ReadAllText(path); } catch (Exception error) { return error.Message; } }")]
    [InlineData("int Run(Func<int> callback) { try { return callback(); } catch { return 0; } }")]
    public void Findings_ForACatchThatKnowsItsFailure_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(string path, bool owned) { var reader = new StreamReader(path); try { return reader.Read(); } finally { if (owned) reader.Dispose(); } }")]
    [InlineData("int Run(string path) { var reader = new StreamReader(path); try { return reader.Read(); } finally { reader.Dispose(); Work(); } }")]
    [InlineData("int Run(string path) { var reader = new StreamReader(path); try { return reader.Read(); } catch (IOException) { return 0; } finally { reader.Dispose(); } }")]
    [InlineData("void Run(string path) { var reader = new StreamReader(path); try { reader = new StreamReader(path); } finally { reader.Dispose(); } }")]
    [InlineData("void Run(string path) { var reader = new StreamReader(path); try { reader.Read(); } finally { reader.Dispose(); } Keep(reader); }")]
    [InlineData("void Run(StreamReader reader) { try { reader.Read(); } finally { reader.Dispose(); } }")]
    [InlineData("sealed class Bag { public void Dispose() { } } void Run() { var bag = new Bag(); try { Work(); } finally { bag.Dispose(); } }")]
    public void Findings_ForAFinallyThatUsingCannotReplace_StaysSilent(string member) => AssertSilent(member);

    private static void AssertFound(string member, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.Collections.Generic; using System.IO; using System.Threading.Tasks; class Sample { static void Work() { } static void Keep(object kept) { } " + member + " }";
}
