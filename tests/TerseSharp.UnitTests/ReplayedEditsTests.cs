using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ReplayedEditsTests
{
    [Theory]
    [InlineData("alpha", "alpha beta", true)]
    [InlineData("alpha", "beta", false)]
    [InlineData("", "alpha", false)]
    public void Expands_IsTrueOnlyWhenTheNewTextContainsTheOldText(string oldText, string newText, bool expected) =>
        Assert.Equal(expected, ReplayedEdits.Expands(new FileService.TextEdit(oldText, newText)));

    [Fact]
    public void Expands_ForAnEntryPickedByOccurrenceOrReplaceAll_IsFalse()
    {
        Assert.False(ReplayedEdits.Expands(new FileService.TextEdit("alpha", "alpha beta", Occurrence: 2)));
        Assert.False(ReplayedEdits.Expands(new FileService.TextEdit("alpha", "alpha beta", ReplaceAll: true)));
    }

    [Theory]
    [InlineData("alpha beta\nomega\n", "alpha beta", true)]
    [InlineData("x\r\nalpha\r\nbeta\r\n", "alpha\nbeta", true)]
    [InlineData("alpha\nomega\n", "alpha beta", false)]
    public void Holds_FindsTheNewTextWhateverTheFilesLineEndings(string text, string newText, bool expected) =>
        Assert.Equal(expected, ReplayedEdits.Holds(text, newText));

    [Theory]
    [InlineData("alpha beta\nomega\n", true)]
    [InlineData("alpha beta\nalpha\n", false)]
    [InlineData("alpha\nomega\n", false)]
    public void Landed_OnlyWhenEveryOldTextLeftSitsInsideTheNewText(string text, bool expected) =>
        Assert.Equal(expected, ReplayedEdits.Landed(text, new FileService.TextEdit("alpha", "alpha beta")));
}
