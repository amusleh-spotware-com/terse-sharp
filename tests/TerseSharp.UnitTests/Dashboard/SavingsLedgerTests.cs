using System.Text.Json;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class SavingsLedgerTests : IDisposable
{
    private const string Huge = "huge.md";

    private readonly string root = Directory.CreateTempSubdirectory("terse-ledger").FullName;

    public SavingsLedgerTests() => File.WriteAllText(Path.Combine(root, Huge), new string('x', (256 * 1024) + 1));

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData("build", 30_000, false, 30_000L, 9_000L)]
    [InlineData("build", 30_001, false, 2_000L, 600L)]
    [InlineData("run_tests", 90_000, false, 2_000L, 600L)]
    [InlineData("run_tests", 90_000, true, 10_000L, 3_000L)]
    [InlineData("build", 9_000, true, 9_000L, 2_700L)]
    [InlineData("find_usages", 120, false, null, null)]
    public void Printed_IsWhatTheShellWouldHaveShown(string tool, int characters, bool failed, long? shown, long? tokens)
    {
        var kept = SavingsLedger.Printed(tool, BuiltInShell.Shown(new(characters, characters * 3L / 10), failed));

        Assert.Equal((shown, tokens), (kept?.Characters, kept?.Tokens));
    }

    [Fact]
    public void Printed_LeavesOutTheLinesOnlyTheServersOwnArgumentsAdd()
    {
        const string Plain = "Test run for A.dll\nPassed!  - Failed:     0\n";
        const string Added = "Data collector 'Blame' message: All tests finished running, Sequence file will not be generated.\nResults File: C:\\t\\a.trx\n";

        var measured = BuiltInShell.Printed(Plain.Insert(Plain.IndexOf('\n', StringComparison.Ordinal) + 1, Added));

        Assert.InRange(measured.Characters, Plain.Length, Plain.Length + 2);
        Assert.InRange(measured.Tokens, TextSize.Of(Plain).Tokens, TextSize.Of(Plain).Tokens + 1);
    }

    [Fact]
    public void Meter_AddsEveryRunOfACommand_AndOneFailureMakesTheCommandAFailure()
    {
        var meter = ShellMeter.Begin();

        Assert.Null(meter.Shown(separately: false));
        ShellMeter.Add(new string('a', 8_000), broken: false, "A");
        Assert.Equal(8_000, meter.Shown(separately: false)?.Characters);
        ShellMeter.Add(new string('a', 8_000), broken: true, "A");
        Assert.Equal(10_000, meter.Shown(separately: false)?.Characters);
    }

    [Fact]
    public void Meter_AfterARunThatIsTriedAgain_KeepsWhatTheOtherCommandsPrinted()
    {
        var meter = ShellMeter.Begin();

        ShellMeter.Add(new string('a', 3_000), broken: false, "A");

        var mark = ShellMeter.Mark;

        ShellMeter.Add(new string('a', 8_000), broken: true, "B");
        ShellMeter.Return(mark);
        ShellMeter.Add(new string('a', 12_000), broken: false, "B");

        Assert.Equal(15_000, meter.Shown(separately: true)?.Characters);
    }

    [Theory]
    [InlineData(true, 20_000L + 20_000L + 10_000L)]
    [InlineData(false, 10_000L)]
    public void Meter_OfSeveralCommands_CutsEachAsItsOwn_AndOfOneCommandTheSum(bool separately, long shown)
    {
        var meter = ShellMeter.Begin();

        ShellMeter.Add(new string('a', 20_000), broken: false, "A");
        ShellMeter.Add(new string('a', 5_000), broken: false, "B");
        ShellMeter.Add(new string('a', 15_000), broken: false, "B");
        ShellMeter.Add(new string('a', 40_000), broken: true, "C");

        Assert.Equal(shown, meter.Shown(separately)?.Characters);
    }

    [Fact]
    public async Task Read_OfASmallFile_IsItsTokensWithTheLineNumbersTheReadToolPrints_AndKnowsItsContent()
    {
        const string Text = "class A\n{\n    int b;\n}\n";

        await WriteAsync("A.cs", Text);

        var first = Assert.Single((await ReadAsync(Arguments("path", "\"A.cs\""), string.Empty)).Files);

        await WriteAsync("A.cs", Text);

        var same = Assert.Single((await ReadAsync(Arguments("path", "\"./A.cs\""), string.Empty)).Files);

        await WriteAsync("A.cs", Text.Replace('b', 'c'));
        await WriteAsync("B.cs", Text);

        var changed = Assert.Single((await ReadAsync(Arguments("path", "\"A.cs\""), string.Empty)).Files);
        var copy = Assert.Single((await ReadAsync(Arguments("path", "\"B.cs\""), string.Empty)).Files);

        Assert.Equal(new TextSize(Text.Length, TextSize.Of(Text).Tokens + 5 + 1), first.Size);
        Assert.Equal(first, same);
        Assert.Equal(3, new[] { first.Key, changed.Key, copy.Key }.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task Read_OfABatch_HoldsEachAnsweredFileOnce()
    {
        await WriteAsync("A.cs", "class A;");
        await WriteAsync("B.cs", "class BB;");

        var both = Arguments("paths", "[\"A.cs\", \"./A.cs\", \"B.cs\", \"missing.cs\"]");

        Assert.Equal([8], await SizesAsync(both, "A.cs\nclass A\n./A.cs\nclass A\nPARTIAL 1 of 2 paths answered\nnext: read_text paths=[\"B.cs\"]"));
        Assert.Equal([9], await SizesAsync(both, "FAILED A.cs\nERROR x\nB.cs\nclass B\nmissing.cs\nNOT_FOUND"));
        Assert.Empty(await SizesAsync(new(both) { ["ref"] = JsonElement.Parse("\"main\"") }, "A.cs\nclass A"));
        Assert.Empty(await SizesAsync(Arguments("path", "\"missing.md\""), string.Empty));
    }

    [Theory]
    [InlineData("startLine", "0", false)]
    [InlineData("lines", "\"\"", false)]
    [InlineData("headings", "false", false)]
    [InlineData("lines", "\"1-2\"", true)]
    [InlineData("section", "\"## A\"", true)]
    public async Task Read_IsPartial_OnlyWhereTheCallAskedForAPart(string name, string value, bool partial)
    {
        await WriteAsync("a.md", "a");

        var whole = Arguments("path", "\"a.md\"");

        Assert.Equal((partial, false), Shape(await ReadAsync(new(whole) { [name] = JsonElement.Parse(value) }, "x")));
        Assert.Equal((false, true), Shape(await ReadAsync(whole, "x\nnext: startLine=9")));
    }

    [Fact]
    public async Task Read_OfPartsOfSeveralFiles_SaysWhatEachReturned_AndAddsUpToTheAnswer()
    {
        const string Answer = "2 files\na.md\n1: some words here\nb.md\n1: x\n2: y";

        await WriteAsync("a.md", "some words here\nmore\n");
        await WriteAsync("b.md", "x\ny\nz\n");

        var files = (await ReadAsync(new(Arguments("paths", "[\"a.md\",\"b.md\"]")) { ["endLine"] = JsonElement.Parse("2") }, Answer)).Files;

        Assert.Equal([32, 14], files.Select(static file => file.ReturnedCharacters));
        Assert.Equal(TextSize.Of(Answer), files[0].Returned + files[1].Returned);
        Assert.All(files, static file => Assert.InRange(file.ReturnedTokens, 1, 20));
    }

    [Fact]
    public async Task Read_OfATextThatSpeaksOfClipping_IsNotClipped()
    {
        await WriteAsync("a.md", "a");

        Assert.Equal((false, false), Shape(await ReadAsync(Arguments("path", "\"a.md\""), "it ends with next: startLine=9\n")));
        Assert.Equal((false, false), Shape(await ReadAsync(Arguments("path", "\"a.md\""), "\nnext: startLine=9\n" + new string('x', 3_000))));
    }

    [Fact]
    public async Task Read_OfABatchClippedInTheMiddle_ClipsThatFileAlone()
    {
        await WriteAsync("a.csv", string.Concat(Enumerable.Repeat("1,2\n", 6_000)));
        await WriteAsync("b.md", new string('x', 5_000));

        var files = (await ReadAsync(Arguments("paths", "[\"a.csv\",\"b.md\"]"), $"2 files\na.csv\n1: 1,2\nnext: startLine=2 (total=6001)\nb.md\n{new string('x', 5_000)}")).Files;

        Assert.Equal([true, false], files.Select(static file => file.Clipped));
        Assert.InRange(files[0].ReturnedTokens, 1, 40);
        Assert.Equal(0, files[1].ReturnedTokens);
    }

    [Fact]
    public void Sent_OfTextThatIsNoUnicode_IsTheRawText_InsteadOfAFailedCall() =>
        Assert.Equal("{\"query\":\"\\ud800\",\"word\":true}", UsageRecorder.Sent(new Dictionary<string, JsonElement> { ["query"] = JsonElement.Parse("\"\\ud800\""), ["word"] = JsonElement.Parse("true") }));

    [Fact]
    public async Task Read_OfAFileTheReadToolRefuses_IsNotKnown_ButAPartOfItIs()
    {
        var whole = Arguments("path", $"\"{Huge}\"");

        await WriteAsync("a.md", "a");

        Assert.Empty(await SizesAsync(whole, string.Empty));
        Assert.Empty(await SizesAsync(Arguments("paths", $"[\"a.md\", \"{Huge}\"]"), $"a.md\nab\n{Huge}\nx"));
        Assert.Equal([(256 * 1024) + 1], await SizesAsync(new(whole) { ["lines"] = JsonElement.Parse("\"1-2\"") }, "one two"));
    }

    [Theory]
    [InlineData("get_symbol_source", "{}", "README.md:3-5\nx", "")]
    [InlineData("get_symbol_source", "{}", "src/Core/Result.cs:3-5\npublic", "src/Core/Result.cs")]
    [InlineData("get_symbol", "{}", "M:X\nat src/Core/Result.cs:3:5 in N", "src/Core/Result.cs")]
    [InlineData("xaml_codebehind", """{"path":"V/A.xaml"}""", "0 handlers", "V/A.xaml V/A.xaml.cs")]
    [InlineData("razor_codebehind", """{"path":"A.razor"}""", "x", "A.razor A.razor.cs")]
    [InlineData("xaml_outline", """{"path":"V/A.xaml"}""", "x", "V/A.xaml")]
    [InlineData("resx_get", """{"path":"S.resx"}""", "9 keys\ncultures=neutral,de,pt-BR  kind=localization", "S.resx S.de.resx S.pt-BR.resx")]
    [InlineData("resx_get", """{"path":"S.fr.resx"}""", "9 keys\ncultures=fr  kind=localization", "S.fr.resx")]
    [InlineData("resx_get", """{"path":"Order.Web.resx"}""", "9 keys\ncultures=neutral  kind=localization", "Order.Web.resx")]
    [InlineData("resx_get", """{"path":"S.resx"}""", "0 keys", "S.resx")]
    public void Paths_AreTheFilesTheAnswerWasMadeFrom(string tool, string arguments, string answer, string expected)
    {
        var passed = JsonElement.Parse(arguments).EnumerateObject().ToDictionary(static argument => argument.Name, static argument => argument.Value, StringComparer.Ordinal);

        Assert.Equal(expected, string.Join(' ', SavingsLedger.Paths(tool, passed, answer)));
    }

    private static (bool Partial, bool Clipped) Shape(FileReads reads) => (reads.Partial, reads.Files.Any(static file => file.Clipped));

    private static Dictionary<string, JsonElement> Arguments(string name, string json) => new() { [name] = JsonElement.Parse(json) };

    private Task WriteAsync(string name, string text) => File.WriteAllTextAsync(Path.Combine(root, name), text, TestContext.Current.CancellationToken);

    private Task<FileReads> ReadAsync(Dictionary<string, JsonElement> arguments, string answer) =>
        SavingsLedger.ReadAsync("read_text", arguments, answer, root, TestContext.Current.CancellationToken);

    private async Task<IEnumerable<long>> SizesAsync(Dictionary<string, JsonElement> arguments, string answer) =>
        (await ReadAsync(arguments, answer)).Files.Select(static file => file.Characters);
}
