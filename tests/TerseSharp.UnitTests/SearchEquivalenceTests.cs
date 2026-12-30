using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SearchEquivalenceTests
{
    private static readonly string Source = Path.Combine(Fixtures.RepositoryRoot, "src");

    private static readonly (string Text, bool Regex, string Glob)[] Asked =
    [
        ("WorkspaceIndexes", false, "*"), ("cancellationToken).ConfigureAwait(false)", false, "**/*.cs"), ("no text of this tree" + " at all", false, "*"), ("=>", false, "TerseSharp.Core/*.cs"),
        ("sealed\r\n", false, "*"), ("PackageReference", false, "**/*.csproj"), (@"class \w+Service\b", true, "**/*.cs"), (@"(?i)todo|fixme", true, "*"), (@"(Read|Write)\w+Async\(", true, "*"),
        (@"^\s*return null;$", true, "**/*.cs"), (@"new\s+List<", true, "TerseSharp.Server/**"), (@"\d{4}-\d\d", true, "*"), (@"[A-Z]{12,}", true, "*"),
    ];

    [Fact]
    public async Task Search_OverSketchedSources_AnswersWhatAScanOfEveryFileAnswers()
    {
        using var tree = new SketchedTree(Source);

        await tree.SearchAsync("first scan draws the sketches");

        foreach (var (text, regex, glob) in Asked)
        {
            var request = new TextSearchRequest([text], glob, regex, MaxResults: 40, Context: 1);

            Assert.Equal(await TextSearchService.SearchUnderAsync(Source, request, TestContext.Current.CancellationToken), await tree.SearchAsync(request));
            Assert.Equal(await TextSearchService.SearchUnderAsync(Source, request with { CountOnly = true, Context = 0 }, TestContext.Current.CancellationToken), await tree.SearchAsync(request with { CountOnly = true, Context = 0 }));
        }
    }

    [Theory]
    [InlineData("WorkspaceIndexes")]
    [InlineData("StringComparison.Ordinal")]
    [InlineData("ImmutableArray<ImmutableArray<string>>")]
    public async Task Search_ForALiteral_CountsEveryLineThatHoldsIt(string literal)
    {
        using var tree = new SketchedTree(Source);
        var lines = 0;

        foreach (var path in tree.Indexes.Paths().Paths.ToArray())
        {
            var text = await File.ReadAllLinesAsync(path.FullPath, TestContext.Current.CancellationToken);

            lines += TextSearchService.IsSearchableFile(path) ? text.Count(line => line.Contains(literal, StringComparison.Ordinal)) : 0;
        }

        var answers = new[] { await tree.SearchAsync(Counted(literal)), await tree.SearchAsync(Counted(literal)) };

        Assert.All(answers, answer => Assert.Contains($"\n{lines} matching lines\n", answer, StringComparison.Ordinal));
    }

    [Fact]
    public void Over_ForEveryFilter_KeepsWhatEachFileAloneWouldKeep()
    {
        var index = PathIndex.Build(Source);
        var filter = PathFilter.For(Source, ["**/*.cs", "*.csproj"], "**/CodeRules/**") with { Name = "index" };
        string[] expected = [.. index.Paths.ToArray().Select(static path => path.RelativePath).Where(static path => IsExpected(path.Replace('\\', '/')))];

        Assert.NotEmpty(expected);
        Assert.Equal(expected, PathSweep.Over(index, filter, TestContext.Current.CancellationToken).Select(static path => path.RelativePath));
    }

    [Fact]
    public void Keeps_ForAHalfOfTheSolution_FollowsTheClosestProjectFolders()
    {
        var root = Path.GetFullPath(Path.Combine(Source, ".."));
        string[] projects = [Path.Combine(root, "src", "A", "A.csproj"), Path.Combine(root, "tests", "T", "T.csproj")];
        var tests = new HalfScope(projects, [projects[1]], wantsTests: true);
        var sources = new HalfScope(projects, [projects[1]], wantsTests: false);

        Assert.True(sources.Keeps(Path.Combine(root, "src", "A", "Deep", "X.cs")));
        Assert.False(tests.Keeps(Path.Combine(root, "src", "A", "X.cs")));
        Assert.True(tests.Keeps(Path.Combine(root, "tests", "T", "X.cs")));
        Assert.False(sources.Keeps(Path.Combine(root, "tests", "T", "X.cs")));
        Assert.False(sources.Keeps(Path.Combine(root, "src", "AB", "X.cs")));
        Assert.False(tests.Keeps(Path.Combine(root, "README.md")));
    }

    [Fact]
    public void Of_ForAnExistingFile_AgreesWithThePortableProofAndCostsNoAllocationOnWindows()
    {
        var known = Fixtures.OrderServicePath;
        var portable = FileProof.Portable(known);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var proof = FileProof.Of(known);
        var spent = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal((portable.Written, portable.Length), (proof.Written, proof.Length));
        Assert.False(FileProof.Of(known + ".absent").IsProven);
        Assert.False(FileProof.Of(Fixtures.RepositoryRoot).IsProven);
        Assert.InRange(spent, 0, OperatingSystem.IsWindows() ? 64 : 2048);
    }

    private static bool IsExpected(string path) =>
        !path.Contains("/CodeRules/", StringComparison.Ordinal)
        && Path.GetFileName(path).Contains("index", StringComparison.OrdinalIgnoreCase)
        && Path.GetExtension(path) is ".cs" or ".csproj";

    private static TextSearchRequest Counted(string literal) => new([literal], "*", Regex: false, MaxResults: 100, CountOnly: true);
}
