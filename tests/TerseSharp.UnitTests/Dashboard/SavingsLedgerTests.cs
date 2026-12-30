using System.Text.Json;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class SavingsLedgerTests : IDisposable
{
    private const string Long = "long.md";
    private const string Huge = "huge.md";
    private const int LongLines = 15_000;

    private readonly string root = Directory.CreateTempSubdirectory("terse-ledger").FullName;

    public SavingsLedgerTests()
    {
        File.WriteAllText(Path.Combine(root, Long), string.Concat(Enumerable.Repeat("ab cd ef\n", LongLines)));
        File.WriteAllText(Path.Combine(root, Huge), new string('x', (256 * 1024) + 1));
    }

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
    public void Meter_AddsEveryRunOfACall_AndOneFailureMakesTheCommandAFailure()
    {
        var meter = ShellMeter.Begin();

        Assert.Null(meter.Shown);
        ShellMeter.Add(new string('a', 8_000), broken: false);
        Assert.Equal(8_000, meter.Shown?.Characters);
        ShellMeter.Add(new string('a', 8_000), broken: true);
        Assert.Equal(10_000, meter.Shown?.Characters);
        ShellMeter.Forget();
        ShellMeter.Add(new string('a', 12_000), broken: false);
        Assert.Equal(12_000, meter.Shown?.Characters);
    }

    [Fact]
    public async Task Baseline_CreditsAFileOnceAndCapsItAtOnePage()
    {
        var ledger = new SavingsLedger();
        var arguments = Arguments("paths", $"[\"{Long}\", \"./{Long}\", \"missing.md\"]");

        var answer = $"3 files\n{Long}\nab\n./{Long}\nab\nNOT_FOUND missing.md\nERROR";

        Assert.Equal(new TextSize(100_000, 25_000), await BaselineAsync(ledger, arguments, answer));
        Assert.Equal(default(TextSize), await BaselineAsync(ledger, arguments, answer));
        Assert.Null(await BaselineAsync(new SavingsLedger(), new(arguments) { ["ref"] = JsonElement.Parse("\"main\"") }, answer));
        Assert.Null(await BaselineAsync(new SavingsLedger(), Arguments("path", "\"missing.md\""), string.Empty));
    }

    [Fact]
    public async Task Baseline_OfASmallFile_IsItsTokensWithTheLineNumbersTheReadToolPrints()
    {
        const string Text = "class A\n{\n    int b;\n}\n";

        await File.WriteAllTextAsync(Path.Combine(root, "A.cs"), Text, TestContext.Current.CancellationToken);

        Assert.Equal(new TextSize(Text.Length, TextSize.Of(Text).Tokens + 5 + 1), await BaselineAsync(new SavingsLedger(), Arguments("path", "\"A.cs\""), string.Empty));
    }

    [Fact]
    public async Task Baseline_OfABatch_HoldsOnlyTheFilesItAnswered()
    {
        await File.WriteAllTextAsync(Path.Combine(root, "A.cs"), "class A;", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "B.cs"), "class B;", TestContext.Current.CancellationToken);

        var both = Arguments("paths", "[\"A.cs\", \"B.cs\"]");
        var ledger = new SavingsLedger();

        Assert.Equal(8, (await BaselineAsync(ledger, both, "A.cs\nclass A\nPARTIAL 1 of 2 paths answered\nnext: read_text paths=[\"B.cs\"]"))?.Characters);
        Assert.Equal(8, (await BaselineAsync(ledger, both, "FAILED A.cs\nERROR x\nB.cs\nclass B"))?.Characters);
    }

    [Theory]
    [InlineData("startLine", "0")]
    [InlineData("lines", "\"\"")]
    [InlineData("headings", "false")]
    public async Task Baseline_WithARangeLeftAtItsDefault_IsTheWholeFile(string name, string value) =>
        Assert.Equal(new TextSize(100_000, 25_000), await BaselineAsync(new SavingsLedger(), new(Arguments("path", $"\"{Long}\"")) { [name] = JsonElement.Parse(value) }, "x"));

    [Fact]
    public void Sent_OfTextThatIsNoUnicode_IsTheRawText_InsteadOfAFailedCall() =>
        Assert.Equal("{\"query\":\"\\ud800\",\"word\":true}", UsageRecorder.Sent(new Dictionary<string, JsonElement> { ["query"] = JsonElement.Parse("\"\\ud800\""), ["word"] = JsonElement.Parse("true") }));

    [Fact]
    public async Task Baseline_OfAFileTheReadToolRefuses_IsNotKnown_ButAPartOfItIsWhatItReturned()
    {
        var ledger = new SavingsLedger();
        var whole = Arguments("path", $"\"{Huge}\"");

        Assert.Null(await BaselineAsync(ledger, whole, string.Empty));
        Assert.Null(await BaselineAsync(ledger, Arguments("paths", $"[\"{Long}\", \"{Huge}\"]"), $"{Long}\nab\n{Huge}\nx"));
        Assert.Equal(TextSize.Of("one two"), await BaselineAsync(ledger, new(whole) { ["lines"] = JsonElement.Parse("\"1-2\"") }, "one two"));
        Assert.Null(await BaselineAsync(ledger, whole, string.Empty));
    }

    [Theory]
    [InlineData("lines")]
    [InlineData("section")]
    [InlineData(null)]
    public async Task Baseline_OfAPartialOrClippedRead_IsWhatItReturned_AndLeavesTheRest(string? partial)
    {
        var ledger = new SavingsLedger();
        var whole = Arguments("path", $"\"{Long}\"");
        var part = partial is null ? whole : new(whole) { [partial] = JsonElement.Parse("\"1-2\"") };
        var answer = new string('x', 984) + "next: startLine=";
        var returned = TextSize.Of(answer);

        Assert.Equal(1_000, returned.Characters);
        Assert.Equal(returned, await BaselineAsync(ledger, part, answer));
        Assert.Equal(new TextSize(100_000, 25_000) - returned, await BaselineAsync(ledger, whole, string.Empty));
        Assert.Equal(default(TextSize), await BaselineAsync(ledger, part, answer));
    }

    [Theory]
    [InlineData("README.md:3-5\nx", null)]
    [InlineData("src/TerseSharp.Core/Result.cs:3-5\npublic", "src/TerseSharp.Core/Result.cs")]
    [InlineData("M:X\nat src/TerseSharp.Core/Result.cs:3:5 in N", "src/TerseSharp.Core/Result.cs")]
    [InlineData("see src/TerseSharp.Core/Result.cs:3", null)]
    public async Task Baseline_ForASymbol_IsTheFileThatDeclaresIt(string answer, string? file)
    {
        long? expected = file is null
            ? null
            : (await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, file), TestContext.Current.CancellationToken)).Length;

        Assert.Equal(expected, (await new SavingsLedger().BaselineAsync("get_symbol_source", new Dictionary<string, JsonElement>(), answer, Fixtures.RepositoryRoot, TestContext.Current.CancellationToken))?.Characters);
    }

    private static Dictionary<string, JsonElement> Arguments(string name, string json) => new() { [name] = JsonElement.Parse(json) };

    private Task<TextSize?> BaselineAsync(SavingsLedger ledger, Dictionary<string, JsonElement> arguments, string answer) =>
        ledger.BaselineAsync("read_text", arguments, answer, root, TestContext.Current.CancellationToken);
}
