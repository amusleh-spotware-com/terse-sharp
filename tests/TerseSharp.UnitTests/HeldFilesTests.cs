using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class HeldFilesTests
{
    private const int Limit = 3;

    private static readonly string Root = Path.GetFullPath("held-root");

    private static readonly FileService.FileWrite[] Held = [new("src/One.cs", "one", Force: true), new("src/Two.cs", "two")];

    [Fact]
    public void Corrected_ForAHeldPathSpelledAbsolute_ReplacesItInPlaceAndKeepsItsForce()
    {
        var full = Path.Combine(Root, "src", "One.cs");

        Assert.Equal(
            [new FileService.FileWrite(full, "ONE", Force: true), Held[1]],
            HeldFiles.Corrected(Root, Held, [new(full, "ONE")], Limit).Value!);
    }

    [Fact]
    public void Corrected_ForAPathTheTokenDoesNotHold_AddsItAfterTheHeldFiles()
    {
        var added = new FileService.FileWrite("src/Three.cs", "three");

        Assert.Equal([.. Held, added], HeldFiles.Corrected(Root, Held, [added], Limit).Value!);
    }

    [Fact]
    public void Corrected_ForAPathHeldTwice_ReplacesTheWriteThatWouldWin() =>
        Assert.Equal(
            ["first", "corrected"],
            HeldFiles.Corrected(Root, [new("a.md", "first"), new("a.md", "last")], [new("a.md", "corrected")], Limit).Value!.Select(file => file.Content));

    [Fact]
    public void Corrected_ForAPathPassedTwice_IsRefusedInsteadOfKeepingTheLast() =>
        Assert.Equal("files= names a.md more than once", HeldFiles.Corrected(Root, Held, [new("a.md", "one"), new("./a.md", "two")], Limit).Error!.Message);

    [Fact]
    public void Corrected_PastTheLimit_IsRefusedWithBothCounts() =>
        Assert.Equal(
            "files= adds 2 file(s) to the 2 the token holds, at most 3 are written in one call",
            HeldFiles.Corrected(Root, Held, [new("a.md", "a"), new("b.md", "b")], Limit).Error!.Message);

    [Fact]
    public void Corrected_ForATokenWithoutARoot_IsRefusedInsteadOfGuessingWhichPathsMatch() =>
        Assert.Contains("dryRun=true first", HeldFiles.Corrected(string.Empty, Held, [new("src/One.cs", "ONE")], Limit).Error!.Remedy, StringComparison.Ordinal);
}
