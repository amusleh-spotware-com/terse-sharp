using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class HeldEditsTests
{
    private static readonly string Root = Path.GetFullPath("held-root");
    private static readonly string Other = Path.Combine(Root, "src", "B.cs");
    private static readonly FileService.TextEdit Beta = new("missing", "BETA");
    private static readonly FileService.TextEdit One = new("one", "ONE", Path: "src/A.cs");
    private static readonly FileService.TextEdit Two = new("two", "TWO", Path: "src/A.cs");

    [Fact]
    public void Corrected_WithAnEmptyNewText_DeletesInsteadOfLandingTheHeldText()
    {
        var corrected = HeldEdits.Corrected(Root, [Beta], new FileService.TextEdit("beta", string.Empty), []);

        Assert.Equal(("beta", string.Empty), (corrected.Value![0].OldText, corrected.Value[0].NewText));
    }

    [Fact]
    public void Corrected_WithALoneEmptyNewTextBesideSeveralHeldEdits_IsRefusedInsteadOfIgnored() =>
        Assert.False(HeldEdits.Corrected(Root, [Beta, Beta], new FileService.TextEdit(null, string.Empty), []).IsOk);

    [Fact]
    public void Corrected_ForAPathHeldBehindAnotherFile_KeepsTheEditsOfTheOtherFile() =>
        Assert.Equal(
            [One, Two, new("x", "X", Path: Other)],
            Merged([One, Two, new("missing", "HELD", Path: "src/B.cs")], new FileService.TextEdit("x", "X", Path: Other)));

    [Fact]
    public void Corrected_ForAnAnchorTheFileHolds_CorrectsThatEditAndNotTheFirstOfItsFile() =>
        Assert.Equal([One, Two with { NewText = "SECOND" }], Merged([One, Two], Two with { NewText = "SECOND" }));

    [Fact]
    public void Corrected_ForAPathTheTokenDoesNotHold_AddsTheEditAfterTheHeldOnes() =>
        Assert.Equal([One, Two, new(null, "new file", Path: "new.md")], Merged([One, Two], new FileService.TextEdit(null, "new file", Path: "new.md")));

    [Fact]
    public void Corrected_ForAPathAloneAtItsPosition_StillMovesTheHeldEditToThatFile() =>
        Assert.Equal([One, Two with { Path = "src/Moved.cs" }], Merged([One, Two], default, new FileService.TextEdit(Path: "src/Moved.cs")));

    [Fact]
    public void Corrected_ForMoreEntriesThanTheFileHolds_IsRefusedByNameInsteadOfTakingAnotherFilesEdit() =>
        Assert.Equal(
            "edits= entry 2 corrects no held edit of 'src/A.cs' and carries no newText= to add one",
            HeldEdits.Corrected(Root, [One, new("x", "X", Path: Other)], default, [new("p", Path: "src/A.cs"), new("q", Path: "src/A.cs")]).Error!.Message);

    [Fact]
    public void Corrected_ForSnippetsOfAFileTheBatchCreates_RewordsTheHeldTextAndStillCreatesIt() =>
        Assert.Equal(
            [One, new(null, "ALPHA BETA", Path: "src/New.cs")],
            Merged([One, new(null, "alpha beta", Path: "src/New.cs")], new FileService.TextEdit("alpha", "ALPHA", Path: "src/New.cs"), new FileService.TextEdit("beta", "BETA", Path: "src/New.cs")));

    [Fact]
    public void Corrected_ForASnippetTheHeldTextLacks_IsRefusedAndNamesTheFile() =>
        Assert.Contains(
            "the text held for 'src/New.cs' did not take every edit",
            HeldEdits.Corrected(Root, [new(null, "alpha", Path: "src/New.cs")], default, [new("gamma", "x", Path: "src/New.cs")]).Error?.Message,
            StringComparison.Ordinal);

    private static FileService.TextEdit[] Merged(FileService.TextEdit[] held, params FileService.TextEdit[] passed) =>
        HeldEdits.Corrected(Root, held, default, passed).Value!;
}
