using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class GlobShapeTests
{
    private const int Seed = 20261230;

    private static readonly string[] Globs =
    [
        "*", "**", "", "*.cs", "*Tests.cs", "Order.cs", "**/*.cs", "**/*Order*.cs", "**/Views/*.xaml", "src/**", "src/**/*.cs", "src/**/I*Factory.cs",
        "src/Core/Order.cs", "src/*/Order.cs", "src\\Core\\*.cs", "**/**/Order.cs", "**/Core/**", "**/Core/**/*.cs", "a/**/b/**/c.cs", "*O*r*e*.cs", "**/*.{cs,xaml}",
        "{src,tests/{unit,e2e}}/**/*.cs", "{src/**/*.cs,notes.md}", "*{Order,View}*", "{,src/}*.cs", "src//Order.cs", "/Order.cs", "Order(1).cs", "*.*", "*.",
    ];

    private static readonly string[] Paths =
    [
        "", "Order.cs", "order.CS", "notes.md", "src/Order.cs", "src\\Core\\Order.cs", "src/Core/Order.cs", "src/Core/Deep/IOrderFactory.cs", "src/Core/Views/OrderView.xaml",
        "tests/unit/OrderTests.cs", "tests/perf/OrderTests.cs", "a/b/c.cs", "a/x/b/y/z/c.cs", "a/x/c.cs", "Core/x.cs", "src/Core", "src/", "src//Order.cs", "/Order.cs", "Order(1).cs",
        "README", "src/README", "\u017Frc/Order.cs", "src/\u212Aernel.cs", "src/Caf\u00E9/Order.cs", "src/line\nbreak.cs",
    ];

    private static readonly string[] GlobPieces = ["*", "**", "/", "\\", "a", "B", "ab", ".cs", "{a,b}", "{a*,**/b}", "{*,x}", "{/a,b}", "{", "}", ",", "?", "k"];

    private static readonly string[] PathPieces = ["/", "/", "\\", "a", "b", "A", "ab", ".cs", "x", "k", "\u212A", "\u00E9", ",", "{"];

    [Fact]
    public void Matches_ForEveryKnownGlobAndPath_AnswersWhatTheExpressionAnswers()
    {
        foreach (var glob in Globs)
        {
            var compiled = FileGlob.Compile(glob);

            Assert.True(compiled.IsShaped, glob);
            Assert.All(Paths, path => Agrees(compiled, glob, path));
        }
    }

    [Fact]
    public void Matches_ForGeneratedGlobsAndPaths_AnswersWhatTheExpressionAnswers()
    {
        var random = new Random(Seed);
        string[] paths = [.. Enumerable.Range(0, 300).Select(_ => Built(random, PathPieces, 9))];
        var shaped = 0;
        var matched = 0;

        for (var round = 0; round < 1500; round++)
        {
            var glob = Built(random, GlobPieces, 7);
            var compiled = FileGlob.Compile(glob);

            shaped += compiled.IsShaped ? 1 : 0;
            matched += Array.FindAll(paths, path => Agrees(compiled, glob, path)).Length;
        }

        Assert.InRange(shaped, 300, 1500);
        Assert.InRange(matched, 1000, int.MaxValue);
    }

    [Theory]
    [InlineData("Order?.cs")]
    [InlineData("src/**.cs")]
    [InlineData("a{b.cs")]
    [InlineData("{*,x}*")]
    [InlineData("{**,a}/b")]
    [InlineData("Caf\u00E9*.cs")]
    public void Compile_ForAGlobTheShapeCannotProve_KeepsTheExpression(string glob) =>
        Assert.False(FileGlob.Compile(glob).IsShaped);

    [Fact]
    public void Matches_ForAShapedGlob_AllocatesNothingPerPath()
    {
        var glob = FileGlob.Compile("src/**/*Order*.cs");
        var before = GC.GetAllocatedBytesForCurrentThread();
        var matched = 0;

        for (var round = 0; round < 10_000; round++)
            matched += glob.MatchesRelative("src/Core/Deep/IOrderFactory.cs") ? 1 : 0;

        Assert.Equal(10_000, matched);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
    }

    private static bool Agrees(FileGlob compiled, string glob, string path)
    {
        var matches = compiled.Matches(path);

        Assert.True(compiled.Expressed(path) == matches, $"'{glob}' over '{path}' answered {matches}");

        return matches;
    }

    private static string Built(Random random, string[] pieces, int longest)
    {
        var text = new StringBuilder();

        for (var count = random.Next(1, longest); count > 0; count--)
            text.Append(pieces[random.Next(pieces.Length)]);

        return text.ToString();
    }
}
