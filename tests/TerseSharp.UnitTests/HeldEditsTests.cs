using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class HeldEditsTests
{
    private static readonly FileService.TextEdit Beta = new("missing", "BETA");

    [Fact]
    public void Corrected_WithAnEmptyNewText_DeletesInsteadOfLandingTheHeldText()
    {
        var corrected = HeldEdits.Corrected([Beta], new FileService.TextEdit("beta", string.Empty), []);

        Assert.Equal(("beta", string.Empty), (corrected.Value![0].OldText, corrected.Value[0].NewText));
    }

    [Fact]
    public void Corrected_WithALoneEmptyNewTextBesideSeveralHeldEdits_IsRefusedInsteadOfIgnored() =>
        Assert.False(HeldEdits.Corrected([Beta, Beta], new FileService.TextEdit(null, string.Empty), []).IsOk);
}
