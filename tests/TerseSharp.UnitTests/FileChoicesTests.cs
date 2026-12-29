using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class FileChoicesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-choices-").FullName;

    private string ProjectPath => Path.Combine(root, "App", "App.csproj");

    [Theory]
    [InlineData("""<ItemGroup Condition="'$(TargetFramework)' != 'net472'"><Compile Remove="**/*.net472.cs" /></ItemGroup>""", false)]
    [InlineData("""<ItemGroup Condition="'$(Configuration)' == 'Debug'"><Compile Remove="Live.cs" /></ItemGroup>""", true)]
    [InlineData("""<PropertyGroup><Skipped Condition="'$(Configuration)' != 'Release'">Live.cs</Skipped><DefaultItemExcludes>$(DefaultItemExcludes);$(Skipped)</DefaultItemExcludes></PropertyGroup>""", true)]
    [InlineData("""<Choose><When Condition="'$(Configuration)' == 'Release'" /><Otherwise><ItemGroup><Compile Remove="Live.cs" /></ItemGroup></Otherwise></Choose>""", true)]
    [InlineData("""<PropertyGroup><EnableDefaultItems Condition="'$(Configuration)' == 'Release'">false</EnableDefaultItems></PropertyGroup>""", true)]
    [InlineData("""<PropertyGroup Condition="'$(Configuration)' == 'Release'"><Optimize>true</Optimize></PropertyGroup>""", false)]
    public async Task Evaluate_ForBothConfigurations_FindsOtherFileChoicesOnlyWhereTheyFollowTheConfiguration(string content, bool differ)
    {
        await WrittenAsync("App/App.csproj", $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>{content}</Project>""");

        var builds = Evaluated();

        Assert.Equal(differ, !builds[0].Choices.SequenceEqual(builds[1].Choices, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Evaluate_AfterASharedFileAppearsAboveTheProject_ReadsItInsteadOfTheRememberedAnswer()
    {
        await WrittenAsync("App/App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>""");

        var before = Evaluated();

        await WrittenAsync("Directory.Build.targets", """<Project><PropertyGroup><DefineConstants>$(DefineConstants);EXTRA</DefineConstants></PropertyGroup></Project>""");

        Assert.DoesNotContain("EXTRA", before[0].Constants);
        Assert.Contains("EXTRA", Evaluated()[0].Constants);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private EvaluatedBuild[] Evaluated()
    {
        MsBuildBootstrap.Ensure();

        return DefinedConstants.Evaluate([Build("Debug"), Build("Release")], TestContext.Current.CancellationToken) ?? [];
    }

    private ProjectBuild Build(string configuration) => new(ProjectPath, new() { ["Configuration"] = configuration });

    private async Task WrittenAsync(string relative, string content)
    {
        var path = Path.Combine(root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
    }
}
