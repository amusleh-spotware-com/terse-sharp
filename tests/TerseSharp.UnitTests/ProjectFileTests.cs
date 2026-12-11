using System.Xml.Linq;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ProjectFileTests : IDisposable
{
    private const string Central = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
          <ItemGroup>
          </ItemGroup>
        </Project>
        """;

    private readonly string root = Directory.CreateTempSubdirectory("terse-project-").FullName;

    private const string CentralDisabled = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
          </PropertyGroup>
        </Project>
        """;

    private const string Enabled = """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
        </Project>
        """;

    private const string EnabledProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
        </Project>
        """;

    private const string EmptyVersions = """
        <Project>
          <ItemGroup>
          </ItemGroup>
        </Project>
        """;

    [Fact]
    public async Task AddPackage_WhenCentralPackageManagementIsInsideTheWorkspace_WritesTheVersionThere()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), Central);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""<PackageVersion Include="Serilog" Version="4.0.0" />""", Props(), StringComparison.Ordinal);
        Assert.Contains("""<PackageReference Include="Serilog" />""", File.ReadAllText(project), StringComparison.Ordinal);
    }
    [Fact]
    public async Task AddPackage_WhenCentralPackageManagementSitsAboveTheWorkspace_IsRefusedAndWritesNothing()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
        var project = Project(Path.Combine("nested", "src"));

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), Central);

        var before = File.ReadAllText(Path.Combine(root, "Directory.Packages.props"));
        var result = await ProjectFile.AddPackage(workspace, project, "Serilog", "4.0.0", dryRun: false);

        Assert.False(result.IsOk);
        Assert.Contains("above the workspace root", result.Error!.Message, StringComparison.Ordinal);
        Assert.Equal(before, Props());
    }
    [Fact]
    public async Task AddPackage_WithoutCentralPackageManagement_WritesTheVersionOnTheReference()
    {
        var project = Project("src");

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""Include="Serilog" Version="4.0.0" """, File.ReadAllText(project), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddPackage_WithDryRun_NamesTheProjectRelativeToTheRootRatherThanByItsAbsolutePath()
    {
        var project = Project("src");

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: true);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("--- " + Path.GetRelativePath(root, project), result.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(root, result.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AddPackage_WhenDirectoryPackagesPropsExistsButCentralManagementIsOff_WritesTheVersionOnTheReference()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), CentralDisabled);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""Include="Serilog" Version="4.0.0" """, File.ReadAllText(project), StringComparison.Ordinal);
        Assert.DoesNotContain("Serilog", Props(), StringComparison.Ordinal);
    }
    [Fact]
    public async Task AddPackage_WhenCentralManagementIsDeclaredInDirectoryBuildProps_WritesTheVersionCentrally()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), EmptyVersions);
        File.WriteAllText(Path.Combine(root, "Directory.Build.props"), Enabled);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""<PackageVersion Include="Serilog" Version="4.0.0" />""", Props(), StringComparison.Ordinal);
    }
    [Fact]
    public async Task AddPackage_WhenCentralManagementIsDeclaredInTheProject_WritesTheVersionCentrally()
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "src")).FullName;
        var project = Path.Combine(directory, "App.csproj");

        File.WriteAllText(project, EnabledProject);
        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), EmptyVersions);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""<PackageVersion Include="Serilog" Version="4.0.0" />""", Props(), StringComparison.Ordinal);
    }
    [Fact]
    public async Task AddPackage_WhenCentralManagementIsAnUnresolvedExpression_TreatsItAsEnabled()
    {
        var project = Project("src");
        var expression = """
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>$(UseCpm)</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
              </ItemGroup>
            </Project>
            """;

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), expression);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""<PackageVersion Include="Serilog" Version="4.0.0" />""", Props(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddPackage_WhenAnUnmanagedPropsFileSitsAboveTheWorkspace_IsNotTreatedAsCentralManagement()
    {
        var workspace = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
        var project = Project(Path.Combine("nested", "src"));

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), CentralDisabled);

        var result = await ProjectFile.AddPackage(workspace, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Contains("""Include="Serilog" Version="4.0.0" """, File.ReadAllText(project), StringComparison.Ordinal);
    }
    [Fact]
    public async Task AddPackage_WithABlankPackage_IsRefused()
    {
        var result = await ProjectFile.AddPackage(root, Project("src"), "  ", "4.0.0", dryRun: false);

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.InvalidArgument, result.Error!.Code);
    }

    [Fact]
    public void ListPackages_ForAProjectThatDoesNotExist_IsRefused()
    {
        var result = ProjectFile.ListPackages(Path.Combine(root, "nope", "Nope.csproj"));

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.DocumentNotFound, result.Error!.Code);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Props() => File.ReadAllText(Path.Combine(root, "Directory.Packages.props"));

    private string Project(string relativeDirectory)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, relativeDirectory)).FullName;
        var path = Path.Combine(directory, "App.csproj");

        File.WriteAllText(path, "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");

        return path;
    }

    [Fact]
    public async Task AddPackage_WithCentralManagement_WritesThePackageVersionIntoAnItemGroup()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), Central);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Equal("ItemGroup", CentralPackageParent("Serilog"));
    }

    [Fact]
    public async Task AddPackage_WhenThePropsFileHasNoItemGroup_CreatesOneForThePackageVersion()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), Enabled);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);
        Assert.Equal("ItemGroup", CentralPackageParent("Serilog"));
    }

    private string CentralPackageParent(string package) =>
        XDocument.Parse(Props())
            .Descendants("PackageVersion")
            .Single(element => element.Attribute("Include")?.Value == package)
            .Parent!.Name.LocalName;

    private const string ConditionedCentral = """
    <Project>
      <PropertyGroup>
        <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
      </PropertyGroup>
      <ItemGroup Condition="'$(TargetFramework)' == 'net8.0'">
        <PackageVersion Include="Pinned" Version="1.0.0" />
      </ItemGroup>
    </Project>
    """;

    [Fact]
    public async Task AddPackage_WhenTheOnlyGroupHoldingVersionsIsConditioned_CreatesAnUnconditionalItemGroup()
    {
        var project = Project("src");

        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), ConditionedCentral);

        var result = await ProjectFile.AddPackage(root, project, "Serilog", "4.0.0", dryRun: false);

        Assert.True(result.IsOk, result.Error?.Message);

        var parent = XDocument.Parse(Props())
            .Descendants("PackageVersion")
            .Single(element => element.Attribute("Include")?.Value == "Serilog")
            .Parent!;

        Assert.Equal("ItemGroup", parent.Name.LocalName);
        Assert.Null(parent.Attribute("Condition"));
    }

    [Fact]
    public async Task PinsAsync_ResolvesEveryDeclaredReferenceToItsOverriddenOrCentralVersion()
    {
        File.WriteAllText(Path.Combine(root, "Directory.Packages.props"), """
        <Project>
          <PropertyGroup>
            <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
          </PropertyGroup>
          <ItemGroup>
            <PackageVersion Include="Alpha" Version="1.0.0" />
            <PackageVersion Include="Beta" Version="2.0.0" />
            <GlobalPackageReference Include="Gamma" Version="3.0.0" />
          </ItemGroup>
        </Project>
        """);
        File.WriteAllText(Path.Combine(root, "Directory.Build.props"), """
        <Project>
          <ItemGroup>
            <PackageReference Include="Beta" />
          </ItemGroup>
        </Project>
        """);
        var project = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "app")).FullName, "App.csproj");
        File.WriteAllText(project, """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
            <PackageReference Include="Alpha" />
            <PackageReference Include="Delta" VersionOverride="4.1.0" />
            <PackageReference Include="Epsilon" Version="$(EpsilonVersion)" />
          </ItemGroup>
        </Project>
        """);

        var pins = await ProjectFile.PinsAsync(root, project);

        PackagePin[] expected = [new("Alpha", "1.0.0"), new("Delta", "4.1.0"), new("Epsilon", "$(EpsilonVersion)"), new("Beta", "2.0.0"), new("Gamma", "3.0.0")];
        Assert.Equal(expected, pins);
    }
}
