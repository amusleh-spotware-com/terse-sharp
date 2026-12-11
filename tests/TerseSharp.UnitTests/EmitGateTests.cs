using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class EmitGateTests
{
    [Fact]
    public void EditedSpans_ForAnInsertionAfterAnEarlierDeletion_AnswersEachRangeInTheNewTextsCoordinates()
    {
        var old = SourceText.From("abcdefgh");
        var edited = old.WithChanges(new TextChange(new TextSpan(1, 2), ""), new TextChange(new TextSpan(6, 0), "XYZ"));
        TextSpan[] expected = [new TextSpan(1, 0), new TextSpan(4, 3)];

        Assert.Equal(expected, EmitGate.EditedSpans(old, edited));
    }
}
