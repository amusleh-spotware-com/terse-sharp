using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class WalkOrderTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-walk-order-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void Of_AnyTree_ListsTheFilesInTheOrderAWalkMeetsThem()
    {
        var random = new Random(7);

        for (var file = 0; file < 400; file++)
            Write(string.Join('/', Enumerable.Range(0, random.Next(5)).Select(_ => "d" + (char)('a' + random.Next(4)))), (char)('a' + random.Next(26)) + "" + file + (random.Next(3) is 0 ? ".xaml" : ".cs"));

        Write("obj", "skipped.xaml");
        Write(".claude/state", "skipped.xaml");
        Write(".claude/skills/one", "kept.xaml");

        string[] walked = [.. WorkspaceFiles.Enumerate(directory.FullName, XamlDocument.IsXaml)];

        Assert.True(walked.Length > 50);
        Assert.Equal(walked, WalkOrder.Of(PathIndex.Build(directory.FullName), XamlDocument.IsXaml));
    }

    [Fact]
    public void Of_AnEmptyTree_ListsNothing() =>
        Assert.Empty(WalkOrder.Of(PathIndex.Build(directory.FullName), static _ => true));

    private void Write(string folder, string name)
    {
        var full = Directory.CreateDirectory(Path.Combine(directory.FullName, folder)).FullName;

        File.WriteAllText(Path.Combine(full, name), "x");
    }
}
