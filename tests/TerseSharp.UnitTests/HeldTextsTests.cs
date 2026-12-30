using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class HeldTextsTests
{
    private static readonly RejectedEdit One = Held(["src/A.cs"], ["class A;\nclass B;\n"]);

    private static readonly RejectedEdit Two = Held(["src/A.cs", "src/B.cs"], ["class A;\n", "class B;\n"]);

    [Fact]
    public void Edited_WithOneHeldFileAndNoPath_ChangesOnlyTheNamedText()
    {
        var edited = HeldTexts.Edited(One, [new FileService.TextEdit("class B;", "sealed class B;")]);

        Assert.Equal(["class A;\nsealed class B;\n"], edited.Value?.Payloads);
    }

    [Fact]
    public void Edited_WithAPathOfABatch_ChangesThatFileAndKeepsTheOther()
    {
        var edited = HeldTexts.Edited(Two, [new FileService.TextEdit("class B;", "sealed class B;", Path: "src/./B.cs")]);

        Assert.Equal(["class A;\n", "sealed class B;\n"], edited.Value?.Payloads);
    }

    [Theory]
    [InlineData(null, "edits[0] carries no path and the token holds 2 files")]
    [InlineData("src/C.cs", "edits[0] names src/C.cs, which the token does not hold")]
    public void Edited_WithAnEntryThatAddressesNoHeldFile_IsRefusedNamingTheHeldOnes(string? path, string message)
    {
        var edited = HeldTexts.Edited(Two, [new FileService.TextEdit("class B;", "sealed class B;", Path: path)]);

        Assert.Equal(message, edited.Error?.Message);
        Assert.Contains("src/A.cs, src/B.cs", edited.Error?.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Edited_WithOneAnchorTheHeldTextLacks_AppliesNoneOfTheEdits()
    {
        var edited = HeldTexts.Edited(One, [new FileService.TextEdit("class A;", "sealed class A;"), new FileService.TextEdit("class C;", "sealed class C;")]);

        Assert.False(edited.IsOk);
        Assert.StartsWith("nothing was written, because the text held for 'src/A.cs' did not take every edit: ", edited.Error?.Message, StringComparison.Ordinal);
    }

    private static RejectedEdit Held(string[] targets, string[] payloads) =>
        new("r1", OperatingSystem.IsWindows() ? @"C:\held" : "/held", "write_text", targets, payloads, [], null, []);
}
