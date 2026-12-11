using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RecordRoundTripTests
{
    [Fact]
    public void Paths_ForUsageRecordsWhosePathContainsASpace_KeepsEveryPathWhole() =>
        Assert.Equal(
            """paths=["src/My Dir/Order Book.cs","src/Plain.cs"]""",
            ArgumentLine.Paths(
            [
                "src/My Dir/Order Book.cs  EXACT ref  src in OrderBook.Add(string, int)  12:5",
                "src/Plain.cs  HEURISTIC ref  test 3:1",
            ]));

    [Theory]
    [InlineData("src/My Dir/Order Book.cs:12-14  HEURISTIC between declarations", "src/My Dir/Order Book.cs")]
    [InlineData("docs/release notes.md  2 hunks  HEURISTIC not a C# document in this workspace", "docs/release notes.md")]
    [InlineData("src/My Dir/Order Book.cs:3,9  EXACT M:Fixture.OrderBook.Add(System.String)", "src/My Dir/Order Book.cs")]
    public void Addressed_ForADiffSymbolsRecordWhosePathContainsASpace_AnswersThePathWhole(string record, string path) =>
        Assert.Equal(path, DiffSymbolService.Addressed(record));
}
