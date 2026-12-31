using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AdviceFoldTests
{
    private const string Open = "TERSE154 info Policy src/A.cs:3:9: A.Open - uses File.Exists, which touches files; take the content as a parameter";
    private const string Save = "TERSE154 info Policy src/B.cs:7:5: B.Save - uses File.Delete, which touches files; take the content as a parameter";
    private const string Clock = "TERSE154 info Policy src/B.cs:9:5: B.Now - uses DateTime.UtcNow, which reads the clock; take the time as a parameter";
    private const string Long = "TERSE101 info Policy src/B.cs:7:5: B.Save - 14 statements exceeds 10";
    private const string Strict = "TERSE154 warning Policy src/C.cs:1:1: C.Run - uses File.Exists, which touches files; take the content as a parameter";
    private const string Analyzer = "CA1822 info Performance src/B.cs:7:5: Member 'Save' can be static; mark it";

    [Fact]
    public void Lines_ForFindingsWithOneFix_PrintsTheFixOnceAndWhatWasFoundAtEachPlace() => Assert.Equal(
        [
            Analyzer,
            Long,
            "TERSE154 info Policy x2; take the content as a parameter",
            "  src/A.cs:3:9: A.Open - uses File.Exists, which touches files",
            "  src/B.cs:7:5: B.Save - uses File.Delete, which touches files",
            Clock,
            Strict,
        ],
        AdviceFold.Lines([Analyzer, Long, Open, Save, Clock, Strict]));

    [Fact]
    public void Lines_WhenVerbose_AreTheFindingsAsTheyWereReported() => Assert.Equal([Open, Save], new GateFindings([Open, Save], 0).Lines(verbose: true));
}
