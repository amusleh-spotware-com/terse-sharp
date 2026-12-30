using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OtherConfigurationTests
{
    [Fact]
    public async Task LinkedAsync_WhenAProjectDoesNotEvaluate_AnswersNoListInsteadOfAnEmptyOne()
    {
        MsBuildBootstrap.Ensure();

        using var workspace = new Microsoft.CodeAnalysis.AdhocWorkspace();
        var project = workspace.CurrentSolution.AddProject("One", "One", Microsoft.CodeAnalysis.LanguageNames.CSharp);
        var missing = project.Solution.WithProjectFilePath(project.Id, Path.GetFullPath("NoSuchProject.csproj")).GetProject(project.Id)!;

        Assert.Null(await ConfigurationBuilds.LinkedAsync([missing], default, ConfigurationBuilds.Budget, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null, "DEBUG", "Release")]
    [InlineData(null, "RELEASE", "Debug")]
    [InlineData(null, "TRACE", "Release")]
    [InlineData("Release", "TRACE", "Debug")]
    [InlineData("debug", "TRACE", "Release")]
    [InlineData("Staging", "TRACE", "Debug")]
    public void Opposite_ForALoadWithoutADebugOrReleaseConstant_StillNamesTheOtherBuild(string? loaded, string defined, string expected) =>
        Assert.Equal(expected, ConfigurationBuilds.Opposite(loaded, [defined]));

    [Fact]
    public void Merged_TakesTheConstantsTheOtherConfigurationEvaluatesAndKeepsWhatTheBuildAddsItself()
    {
        Assert.Equal(
            ["TRACE", "NET11_0", "RELEASE", "LIVE"],
            OtherConfiguration.Merged(["TRACE", "LOCAL", "NET11_0", "RELEASE"], ["TRACE", "DEBUG", "LOCAL"], ["TRACE", "LIVE", "RELEASE"]));
        Assert.Equal(["RELEASE", "DEBUG"], OtherConfiguration.Merged(["RELEASE"], ["DEBUG"], ["DEBUG", "RELEASE"]));
    }

    [Theory]
    [InlineData("Core(net11.0)", "net11.0")]
    [InlineData("Core", null)]
    [InlineData("Other(net11.0)", null)]
    public void Framework_IsReadOnlyFromTheSuffixAMultiTargetedProjectCarries(string name, string? expected) =>
        Assert.Equal(expected, OtherConfiguration.Framework(name, Path.Combine("src", "Core.csproj")));
}
