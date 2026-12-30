using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UnrestoredProjectsTests
{
    [Fact]
    public void Find_NamesOnlyTheProjectThePredicateCallsUnrestored()
    {
        using var workspace = new AdhocWorkspace();
        var fresh = Added(workspace, "Fresh");

        Added(workspace, "Restored");

        var missing = UnrestoredProjects.Find(workspace.CurrentSolution, project => project.Id == fresh.Id);

        Assert.Equal([fresh.FilePath!], missing);
    }

    [Fact]
    public void Find_ListsAMultiTargetedProjectOnce()
    {
        using var workspace = new AdhocWorkspace();

        Added(workspace, "Multi");
        Added(workspace, "Multi");

        Assert.Single(UnrestoredProjects.Find(workspace.CurrentSolution, _ => true));
    }

    [Fact]
    public void Find_WhenEveryProjectIsRestored_ReportsNothing()
    {
        using var workspace = new AdhocWorkspace();

        Added(workspace, "Restored");

        Assert.Empty(UnrestoredProjects.Find(workspace.CurrentSolution, _ => false));
    }

    [Fact]
    public async Task AssetsPresent_IsFalseUntilTheAssetsFileExists()
    {
        var directory = Directory.CreateTempSubdirectory("terse-restore-");

        try
        {
            var project = Path.Combine(directory.FullName, "Fresh.csproj");

            await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />", TestContext.Current.CancellationToken);

            Assert.False(UnrestoredProjects.AssetsPresent(project));

            Directory.CreateDirectory(Path.Combine(directory.FullName, "obj"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "obj", "project.assets.json"), "{}", TestContext.Current.CancellationToken);

            Assert.True(UnrestoredProjects.AssetsPresent(project));
            Assert.False(UnrestoredProjects.IsUnrestored(project));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("'$(TargetFramework)' == 'net11.0'")]
    [InlineData("'$(TargetFramework)' != 'netstandard2.0'")]
    public async Task Of_ForAnUnrestoredProjectWithATestPackageForOneFramework_CallsOnlyThatFrameworkATest(string condition)
    {
        var directory = Directory.CreateTempSubdirectory("terse-framework-");

        try
        {
            var path = Path.Combine(directory.FullName, "Checks.csproj");

            await File.WriteAllTextAsync(path, $$"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFrameworks>net11.0;netstandard2.0</TargetFrameworks></PropertyGroup><ItemGroup Condition="{{condition}}"><PackageReference Include="xunit.v3" Version="3.0.0" /></ItemGroup></Project>""", TestContext.Current.CancellationToken);

            using var workspace = new AdhocWorkspace();

            Assert.Equal("test", TestScope.Of(Added(workspace, "Checks(net11.0)", path)));
            Assert.Equal("src", TestScope.Of(Added(workspace, "Checks(netstandard2.0)", path)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Project Added(AdhocWorkspace workspace, string name, string? path = null) =>
        workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            name,
            name,
            LanguageNames.CSharp,
            filePath: path ?? Path.Combine(Path.GetTempPath(), name + ".csproj")));

    [Theory]
    [InlineData("src/App/obj/Debug/net11.0/App.dll", true)]
    [InlineData("src/App/obj/x64/Release/net11.0/win-x64/App.dll", true)]
    [InlineData("", true)]
    [InlineData("artifacts/obj/App/debug/App.dll", false)]
    [InlineData("src/App/obj/App/Debug/net11.0/App.dll", false)]
    [InlineData("src/App/build/tmp/App.dll", false)]
    [InlineData("src/App/objects/Debug/App.dll", false)]
    public void UsesDefaultFolder_IsTrueOnlyWhenTheBuildWritesUnderTheProjectsOwnObj(string intermediate, bool expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "terse-layout");
        var assembly = intermediate.Length is 0 ? null : Path.Combine(root, intermediate);

        Assert.Equal(expected, UnrestoredProjects.UsesDefaultFolder(Path.Combine(root, "src", "App", "App.csproj"), assembly));
    }
}
