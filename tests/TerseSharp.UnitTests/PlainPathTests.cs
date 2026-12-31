using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PlainPathTests
{
    private static readonly string[] Segments = ["a", "Core", "nul", "COM1.txt", "CONIN$", ".", "..", ".git", "x.", "x ", " x", "PROGRA~1", "b.cs", "", "...", "OrderService.cs"];
    private static readonly string[] Roots = OperatingSystem.IsWindows() ? ["C:\\", "c:\\", "C:", "\\\\server\\share\\", "\\", "", "C:/"] : ["/", "//", ""];
    private static readonly char[] Separators = OperatingSystem.IsWindows() ? ['\\', '/'] : ['/'];

    [Fact]
    public void Full_ForThousandsOfRandomPaths_IsWhatTheFrameworkAnswers()
    {
        var random = new Random(12);
        var plain = 0;

        for (var round = 0; round < 20_000; round++)
        {
            var path = Drawn(random);

            if (path.Length is 0)
                continue;

            Assert.Equal(Path.GetFullPath(path), PlainPath.Full(path));
            plain += PlainPath.IsFull(path) ? 1 : 0;
        }

        Assert.True(plain > 200);
    }

    [Theory]
    [InlineData("repo", "repo", true)]
    [InlineData("repo", "repo/src/A.cs", true)]
    [InlineData("repo/", "repo/src/../src/A.cs", true)]
    [InlineData("repo", "repoEvil/A.cs", false)]
    [InlineData("repo/src", "repo", false)]
    [InlineData("repo", "repo/../other/A.cs", false)]
    public void Contains_ComparesWholeSegments(string root, string candidate, bool isInside)
    {
        var home = Path.GetFullPath(Path.GetTempPath());

        Assert.Equal(isInside, PathBoundary.Contains(Path.Join(home, root), Path.Join(home, candidate)));
    }

    private static string Drawn(Random random)
    {
        var path = new System.Text.StringBuilder(Roots[random.Next(Roots.Length)]).Append(Segments[random.Next(Segments.Length)]);
        var count = random.Next(5);

        for (var segment = 0; segment < count; segment++)
            path.Append(Separators[random.Next(8) is 0 ? Separators.Length - 1 : 0]).Append(Segments[random.Next(Segments.Length)]);

        return path.ToString();
    }
}
