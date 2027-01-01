using TerseSharp.Core;
namespace TerseSharp.UnitTests;

public sealed class EvaluationMemoTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("terse-evaluation-");
    private readonly WorkspaceSync sync;
    private readonly EvaluationMemo memo;

    private int evaluations;

    public EvaluationMemoTests()
    {
        MsBuildBootstrap.Ensure();
        sync = new(root.FullName, default);
        memo = new(root.FullName, sync);
        File.WriteAllText(ProjectPath, "<Project><Import Project=\"shared.props\" /></Project>");
        File.WriteAllText(PropsPath, Declaring("One"));
    }

    private string ProjectPath => Path.Combine(root.FullName, "Demo.csproj");

    private string PropsPath => Path.Combine(root.FullName, "shared.props");

    [Fact]
    public void Of_WhileNothingChanged_EvaluatesOnce()
    {
        sync.Watching();

        Assert.Equal(["Flavour = One  shared.props"], Read());
        Assert.Equal(["Flavour = One  shared.props"], Read());
        Assert.Equal(1, evaluations);
    }

    [Fact]
    public void Of_AfterAnImportedFileChanged_EvaluatesAgainBeforeAnyWatcherEvent()
    {
        sync.Watching();
        Read();

        File.WriteAllText(PropsPath, Declaring("Two!"));

        Assert.Equal(["Flavour = Two!  shared.props"], Read());
    }

    [Fact]
    public void Of_AfterAnInheritedFileAppears_EvaluatesAgain()
    {
        sync.Watching();
        Read();

        File.WriteAllText(Path.Combine(root.FullName, "Directory.Build.props"), Declaring("Three"));
        Read();

        Assert.Equal(2, evaluations);
    }

    [Fact]
    public void Of_AfterAnyFileOfTheTreeWasTouched_EvaluatesAgain()
    {
        sync.Watching();
        Read();
        sync.Notice(Path.Combine(root.FullName, "obj", "Demo.csproj.nuget.g.props"));
        Read();

        Assert.Equal(2, evaluations);
    }

    [Fact]
    public void Of_WithoutAWatcher_EvaluatesEveryTime()
    {
        sync.Off();
        Read();
        Read();

        Assert.Equal(2, evaluations);
    }

    [Theory]
    [InlineData("<Import Project=\"local.props\" Condition=\"Exists('local.props')\" />", 1)]
    [InlineData("<Import Project=\"$(MSBuildThisFileDirectory)local.props\" Condition=\"Exists('$(MSBuildThisFileDirectory)local.props')\" />", 1)]
    [InlineData("<Import Project=\"local.*.props\" />", 2)]
    [InlineData("<Import Project=\"$([System.IO.Path]::GetFullPath('$(Absent)'))\" Condition=\"'$(Absent)' != ''\" />", 2)]
    [InlineData("<PropertyGroup><Flavour Condition=\"Exists('local.props')\">Late</Flavour></PropertyGroup>", 2)]
    public void Of_AfterASkippedImportOutsideTheRootAppears_EvaluatesAgain(string import, int before)
    {
        var inside = Directory.CreateDirectory(Path.Combine(root.FullName, "src")).FullName;
        var project = Path.Combine(inside, "Inner.csproj");

        File.WriteAllText(project, "<Project><Import Project=\"../shared.props\" /></Project>");
        File.WriteAllText(PropsPath, "<Project>" + import + "</Project>");

        foreach (var file in new[] { PropsPath, project })
            File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var inner = Watched(inside);

        Settled(PropsPath);
        inner.Of(project, EvaluatedInside);
        inner.Of(project, EvaluatedInside);
        Assert.Equal(before, evaluations);

        File.WriteAllText(Path.Combine(root.FullName, "local.props"), Declaring("Late"));
        File.WriteAllText(Path.Combine(root.FullName, "local.a.props"), Declaring("Late"));
        inner.Of(project, EvaluatedInside);
        Assert.Equal(before + 1, evaluations);
    }

    private EvaluatedProperties EvaluatedInside(string path)
    {
        evaluations++;

        return ProjectEvaluation.Read(Path.Combine(root.FullName, "src"), path);
    }

    [Fact]
    public void Of_WhenAnOutsideImportIsSavedWhileItIsRead_EvaluatesAgain()
    {
        var inside = Directory.CreateDirectory(Path.Combine(root.FullName, "src")).FullName;
        var project = Path.Combine(inside, "Inner.csproj");

        File.WriteAllText(project, "<Project><Import Project=\"../shared.props\" /></Project>");
        Settled(PropsPath);

        var inner = Watched(inside);

        inner.Of(project, path =>
        {
            var stale = Evaluated(path);

            File.WriteAllText(PropsPath, Declaring("Two"));

            return stale with { Inputs = Evaluated(path).Inputs };
        });

        Assert.Equal(["Flavour = Two  shared.props"], inner.Of(project, Evaluated).Declared.Select(static property => property.Line));
    }

    private static void Settled(string path)
    {
        while (!FileProof.Settled(path).IsProven)
            Thread.SpinWait(100_000);
    }

    private EvaluationMemo Watched(string folder)
    {
        sync.Watching();

        return new(folder, sync);
    }

    public void Dispose()
    {
        sync.Dispose();
        root.Delete(recursive: true);
    }

    private static string Declaring(string value) => "<Project><PropertyGroup><Flavour>" + value + "</Flavour></PropertyGroup></Project>";

    private string[] Read() => [.. memo.Of(ProjectPath, Evaluated).Declared.Select(static property => property.Line)];

    private EvaluatedProperties Evaluated(string path)
    {
        evaluations++;

        return ProjectEvaluation.Read(root.FullName, path);
    }
}
