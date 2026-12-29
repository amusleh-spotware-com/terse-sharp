using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OtherBuildTests
{
    [Fact]
    public void Symbols_SwapsDebugAndReleaseAndHasNoAnswerForAnyOtherBuild()
    {
        Assert.Equal(["NET11_0", "RELEASE"], OtherBuild.Symbols(["DEBUG", "NET11_0"])!);
        Assert.Equal(["NET11_0", "DEBUG"], OtherBuild.Symbols(["NET11_0", "RELEASE"])!);
        Assert.Null(OtherBuild.Symbols(["NET11_0", "STAGING"]));
        Assert.Null(OtherBuild.Symbols(["DEBUG", "RELEASE"]));
    }

    [Fact]
    public async Task CompilingAsync_KeepsOnlyTheFilesWhoseLineTheOtherConfigurationCompiles()
    {
        using var workspace = new AdhocWorkspace();
        var bare = workspace.CurrentSolution.AddProject("One", "One", LanguageNames.CSharp).WithParseOptions(CSharpParseOptions.Default.WithPreprocessorSymbols("DEBUG"));
        var released = bare.AddDocument("Released.cs", "#if !DEBUG\nclass Released;\n#endif", filePath: Path.GetFullPath("Released.cs"));
        var extra = released.Project.AddDocument("Extra.cs", "#if EXTRA\nclass Extra;\n#endif", filePath: Path.GetFullPath("Extra.cs"));
        InactiveSite[] sites = [new(released.Id, "Released.cs", 2, "Released", string.Empty), new(extra.Id, "Extra.cs", 2, "Extra", string.Empty)];

        var both = await OtherBuild.CompilingAsync(extra.Project.Solution, default, sites, TestContext.Current.CancellationToken);
        var neither = await OtherBuild.CompilingAsync(extra.Project.Solution, default, sites[1..], TestContext.Current.CancellationToken);

        Assert.Equal([Path.GetFullPath("Released.cs")], both!.Value.Paths);
        Assert.Null(neither);
    }
}
