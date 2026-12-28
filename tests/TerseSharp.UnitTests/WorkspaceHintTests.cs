using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class WorkspaceHintTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "wt", "fix-123", "src");

    [Theory]
    [InlineData("Demo.slnx", 1)]
    [InlineData("demo", 2)]
    [InlineData("fix-123", 3)]
    [InlineData("src", 4)]
    [InlineData("fix-123/", 3)]
    [InlineData("fix-123/src", 6)]
    [InlineData("fix-123/src/", 6)]
    [InlineData("src/Demo.slnx", 6)]
    [InlineData("fix-12", int.MaxValue)]
    [InlineData("ix-123/src", int.MaxValue)]
    [InlineData("wt", int.MaxValue)]
    [InlineData("mo.slnx", int.MaxValue)]
    public void Matched_ForAName_AcceptsWholeNamesAndTrailingFoldersOnly(string hint, int tier) =>
        Assert.Equal(tier, WorkspaceHint.Matched(Path.Combine(Root, "Demo.slnx"), Root, "fix-123", hint));

    [Fact]
    public void Matched_ForARootedPath_AcceptsTheSolutionAndItsFolderOnly()
    {
        var solution = Path.Combine(Root, "Demo.slnx");
        string[] hints = [solution, Root, Root + Path.DirectorySeparatorChar, Root[..^1], Path.GetTempPath(), Path.Combine(Path.GetTempPath(), "src")];

        Assert.Equal([0, 4, 4, int.MaxValue, int.MaxValue, int.MaxValue], hints.Select(hint => WorkspaceHint.Matched(solution, Root, "fix-123", hint)));
    }
}
