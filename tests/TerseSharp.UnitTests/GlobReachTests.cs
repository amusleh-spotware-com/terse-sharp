using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class GlobReachTests
{
    [Theory]
    [InlineData("AppData/Local/Temp/*.{sln,slnx}", "AppData/Local/Temp", 0)]
    [InlineData("logs\\*.txt", "logs", 0)]
    [InlineData("src/**/*.cs", "src", int.MaxValue)]
    [InlineData("a/{b/c,d}/*.cs", "a", 2)]
    [InlineData("*/x.cs", "", 1)]
    [InlineData("*.cs", "", int.MaxValue)]
    public void From_ForAGlob_NamesTheFolderAndDepthItCanReach(string glob, string folder, int depth) =>
        Assert.Equal(new GlobReach(folder, depth), GlobReach.From(glob));
}
