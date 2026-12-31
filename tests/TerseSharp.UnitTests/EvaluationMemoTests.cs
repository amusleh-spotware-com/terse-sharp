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
        memo = new(sync);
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
