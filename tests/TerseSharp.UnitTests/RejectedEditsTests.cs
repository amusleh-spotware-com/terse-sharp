using TerseSharp.Core;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed class RejectedEditsTests
{
    [Fact]
    public void Origin_OfATokenPushedOutOfTheHeldWindow_StillNamesTheToolThatIssuedIt()
    {
        var first = RejectedEdits.Remember("root", "edit_text", ["a.cs"], ["x"]);

        for (var index = 0; index < RejectedEdits.Capacity; index++)
            RejectedEdits.Remember("root", "write_text", ["b.md"], ["y"]);

        var origin = RejectedEdits.Origin(first);
        var answer = EditTools.Unknown(first, "write_text");

        Assert.Null(RejectedEdits.Recall(first));
        Assert.True(origin.Issued);
        Assert.Equal("edit_text", origin.Tool);
        Assert.Contains("retryWith=" + first + " was issued by edit_text and has expired", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("names no held rejection", answer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("r2147483647")]
    [InlineData("r0")]
    [InlineData("token")]
    public void Origin_OfATokenThisProcessNeverIssued_SaysSo(string token)
    {
        Assert.False(RejectedEdits.Origin(token).Issued);
        Assert.Contains("was never issued by this server process", EditTools.Unknown(token, "write_text"), StringComparison.Ordinal);
    }

    [Fact]
    public void Carried_ForABatchRefusedOnlyForWantingForce_EndsWithATokenHoldingEveryFile()
    {
        var refusal = Errors.Invalid(FileService.UnforcedRefusal + "a.cs, b.cs", "pass force=true");
        var answer = EditTools.Carried(Result.Fail<string>(refusal), new EditTools.Carry("write_text", ["a.cs", "b.cs"], ["class A;", "class B;"]), "root");
        var last = answer.Split('\n')[^1];

        Assert.StartsWith("ERROR InvalidArgument", answer, StringComparison.Ordinal);
        Assert.Contains("the retry is the token plus force=true", answer, StringComparison.Ordinal);
        Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);

        var held = RejectedEdits.Recall(last["retryWith=".Length..]);

        Assert.NotNull(held);
        Assert.Equal(["a.cs", "b.cs"], held!.Targets);
        Assert.Equal(["class A;", "class B;"], held.Payloads);
    }

    [Fact]
    public void Carried_ForABatchRefusedForAnyOtherInvalidArgument_IssuesNoToken()
    {
        var answer = EditTools.Carried(Result.Fail<string>(Errors.Invalid("content is empty", "pass content")), new EditTools.Carry("write_text", ["a.cs", "b.cs"], ["x", "y"]), "root");

        Assert.DoesNotContain("retryWith=", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Carried_ForAWriteWithForceAndOverwrite_HoldsBothBesideTheContent()
    {
        var direct = RejectedEdits.Recall(RejectedEdits.Remember("root", "write_text", ["a.cs", "b.md"], ["class A;", "b"], forced: [true, false], overwrite: true));
        var refusal = Errors.Invalid(FileService.UnforcedRefusal + "a.cs, b.cs", "pass force=true");
        var answer = EditTools.Carried(Result.Fail<string>(refusal), new EditTools.Carry("write_text", ["a.cs", "b.cs"], ["class A;", "class B;"], Forced: [false, true], Overwrite: true), "root");
        var carried = RejectedEdits.Recall(answer.Split('\n')[^1]["retryWith=".Length..]);

        Assert.NotNull(direct);
        Assert.Equal([true, false], direct!.Forced!);
        Assert.True(direct.Overwrite);
        Assert.NotNull(carried);
        Assert.Equal([false, true], carried!.Forced!);
        Assert.True(carried.Overwrite);
    }

    [Fact]
    public void Recall_OfATokenBehindFortyNewerOnes_StillHoldsWhatItWasIssuedFor()
    {
        var first = RejectedEdits.Remember("root", "replace_symbol", ["A.Run"], ["void Run() { }"]);

        for (var index = 0; index < 40; index++)
            RejectedEdits.Remember("root", "write_text", ["b.md"], ["y"]);

        var held = RejectedEdits.Recall(first);

        Assert.NotNull(held);
        Assert.Equal(["void Run() { }"], held!.Payloads);
    }

    [Fact]
    public void Recall_WhenTheHeldTextOutgrowsItsBudget_DropsTheOldestAndKeepsTheNewest()
    {
        var large = new string('x', 3 * 1024 * 1024);
        var first = RejectedEdits.Remember("root", "write_text", ["a.md"], [large]);
        var second = RejectedEdits.Remember("root", "write_text", ["b.md"], [large]);

        Assert.Null(RejectedEdits.Recall(first));
        Assert.NotNull(RejectedEdits.Recall(second));
    }

    [Fact]
    public void Unknown_ForAnExpiredToken_SaysHowManyNewerOnesWereIssued()
    {
        var first = RejectedEdits.Remember("root", "edit_text", ["a.cs"], ["x"]);

        for (var index = 0; index < RejectedEdits.Capacity; index++)
            RejectedEdits.Remember("root", "write_text", ["b.md"], ["y"]);

        Assert.Matches("has expired - [0-9]+ newer issued since, and at most [0-9]+ are held", EditTools.Unknown(first, "edit_text"));
    }

    [Fact]
    public void Merged_ForSeveralTokens_HoldsTheTargetsAndEditsOfAll()
    {
        FileService.TextEdit edit = new("a", "b", Path: "a.cs");
        var first = RejectedEdits.Remember("root", "edit_text", ["a.cs"], ["b"], edits: [edit]);
        var second = RejectedEdits.Remember("root", "edit_text", ["b.cs"], ["b"], edits: [edit with { Path = "b.cs" }]);
        var merged = HeldTokens.Merged(first + ", " + second);

        Assert.Equal(["a.cs", "b.cs"], merged?.Targets);
        Assert.Equal(2, merged?.Edits?.Count);
        Assert.Equal(first, HeldTokens.First(first + "," + second));
        Assert.False(HeldTokens.Joins(RejectedEdits.Recall(RejectedEdits.Remember("root", "replace_symbol", ["A.Run"], ["void Run() { }"]))));
    }
}
