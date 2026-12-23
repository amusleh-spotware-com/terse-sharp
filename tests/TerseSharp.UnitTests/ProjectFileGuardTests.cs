using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ProjectFileGuardTests
{
    private const string Original = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
        </Project>
        """;

    [Fact]
    public void OnlyRedundantCompileItems_ForTheItemMsBuildAdds_IsAttributable()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(Original, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenAConcurrentEditAlsoLanded_IsRefused()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(Original, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenALineWasRemoved_IsRefused()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(Original, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_ForACompileItemNamingAnotherFile_IsRefused()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="SomethingElse.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(Original, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_ForAnUnchangedFile_IsAttributable() =>
        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(Original, Original, ["src/IOrderService.cs"]));

    [Fact]
    public async Task CaptureAsync_WithNoAddedFiles_TakesNoSnapshot() =>
        Assert.Null(await ProjectFileGuard.CaptureAsync("any.csproj", [], TestContext.Current.CancellationToken));

    [Fact]
    public async Task CaptureAsync_ForAProjectThatDoesNotExist_TakesNoSnapshot() =>
        Assert.Null(await ProjectFileGuard.CaptureAsync("terse-no-such-project.csproj", ["a.cs"], TestContext.Current.CancellationToken));

    [Fact]
    public void OnlyRedundantCompileItems_WhenMsBuildExpandedASelfClosingRoot_IsAttributable()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(
            """<Project Sdk="Microsoft.NET.Sdk" />""",
            rewritten,
            ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenAnExpandedRootAlsoGainedAProperty_IsRefused()
    {
        var rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <LangVersion>preview</LangVersion>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(
            """<Project Sdk="Microsoft.NET.Sdk" />""",
            rewritten,
            ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenMsBuildRespacedAnUntouchedSelfClosingTag_IsAttributable()
    {
        const string hand = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog" Version="5.3.4"/>
              </ItemGroup>
            </Project>
            """;

        const string rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog" Version="5.3.4" />
              </ItemGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenMsBuildJoinedAMultiLineElement_IsAttributable()
    {
        const string hand = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog"
                                  Version="5.3.4" />
              </ItemGroup>
            </Project>
            """;

        const string rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog" Version="5.3.4" />
              </ItemGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenAnAttributeValueAlsoChanged_IsRefused()
    {
        const string hand = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog" Version="5.3.4"/>
              </ItemGroup>
            </Project>
            """;

        const string rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="NLog" Version="6.0.0" />
              </ItemGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenACommentAlsoChanged_IsRefused()
    {
        const string hand = """
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- owned by the trading team -->
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
            </Project>
            """;

        const string rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- owned by the risk team -->
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.False(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenTheItemLandedInAnExistingItemGroup_IsAttributable()
    {
        const string hand = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <EmbeddedResource Remove="**/*.resx"/>
              </ItemGroup>
            </Project>
            """;

        const string rewritten = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <EmbeddedResource Remove="**/*.resx" />
                <Compile Include="IOrderService.cs" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/IOrderService.cs"]));
    }

    [Fact]
    public void OnlyRedundantCompileItems_WhenTheItemLandedInAnEmptyItemGroup_IsAttributable()
    {
        const string hand = """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
          </ItemGroup>
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
        </Project>
        """;

        const string rewritten = """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
            <Compile Include="Bonds\AccruedAmount.cs" />
          </ItemGroup>
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
        </Project>
        """;

        Assert.True(ProjectFileGuard.OnlyRedundantCompileItems(hand, rewritten, ["src/Bonds/AccruedAmount.cs"]));
    }

    [Fact]
    public async Task RestoreAsync_WhileAnotherProcessHoldsTheProjectFileOpen_StillPutsTheOriginalBytesBack()
    {
        var directory = Directory.CreateTempSubdirectory("terse-project-held-");

        try
        {
            var snapshot = await RewrittenAsync(directory, Original, WithCompileItem);

            await using (new FileStream(snapshot.ProjectPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                Assert.True(await ProjectFileGuard.RestoreAsync(snapshot, TestContext.Current.CancellationToken));

            Assert.Equal(Original, await File.ReadAllTextAsync(snapshot.ProjectPath, TestContext.Current.CancellationToken));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RestoreAsync_WhenAConcurrentEditAlsoLanded_KeepsTheEditAndDropsOnlyTheRedundantItem()
    {
        var directory = Directory.CreateTempSubdirectory("terse-project-raced-");

        try
        {
            var raced = WithCompileItem.Replace("net10.0", "net11.0", StringComparison.Ordinal);
            var snapshot = await RewrittenAsync(directory, Original, raced);

            Assert.True(await ProjectFileGuard.RestoreAsync(snapshot, TestContext.Current.CancellationToken));

            var settled = await File.ReadAllTextAsync(snapshot.ProjectPath, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("<Compile", settled, StringComparison.Ordinal);
            Assert.Contains("<TargetFramework>net11.0</TargetFramework>", settled, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RestoreAsync_WhenAnAddedItemIsSpelledAWayItCannotTakeOut_ReportsItInsteadOfSuccess()
    {
        var directory = Directory.CreateTempSubdirectory("terse-unrestored-");

        try
        {
            const string Before = "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>";
            const string After = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><Nullable>enable</Nullable></PropertyGroup><ItemGroup><Compile Include='IOrderService.cs'/></ItemGroup></Project>";
            var snapshot = await RewrittenAsync(directory, Before, After);

            Assert.False(await ProjectFileGuard.RestoreAsync(snapshot, TestContext.Current.CancellationToken));
            Assert.Equal(After, await File.ReadAllTextAsync(snapshot.ProjectPath, TestContext.Current.CancellationToken));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Unrestored_NamesOnlyTheItemsToDeleteAndNeverAResetOfTheFile()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "repo"));
        var note = ProjectFileGuard.Unrestored(root, [new(Path.Combine(root, "src", "App", "App.csproj"), [], [Path.Combine(root, "src", "App", "Bonds", "Price.cs")])]);

        Assert.StartsWith("\nWARNING src/App/App.csproj still lists the new file(s)", note, StringComparison.Ordinal);
        Assert.EndsWith("<Compile Include=\"Bonds\\Price.cs\" />", note, StringComparison.Ordinal);
        Assert.DoesNotContain("ref=", note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreAsync_WhenTheProjectAlreadyDeclaredTheItem_LeavesItInARacedFile()
    {
        var directory = Directory.CreateTempSubdirectory("terse-project-declared-");

        try
        {
            var raced = WithCompileItem.Replace("net10.0", "net11.0", StringComparison.Ordinal);
            var snapshot = await RewrittenAsync(directory, WithCompileItem, raced);

            Assert.True(await ProjectFileGuard.RestoreAsync(snapshot, TestContext.Current.CancellationToken));
            Assert.Equal(raced, await File.ReadAllTextAsync(snapshot.ProjectPath, TestContext.Current.CancellationToken));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string WithCompileItem = """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
      </PropertyGroup>
      <ItemGroup>
        <Compile Include="IOrderService.cs" />
      </ItemGroup>
    </Project>
    """;

    private static async Task<ProjectSnapshot> RewrittenAsync(DirectoryInfo directory, string before, string after)
    {
        var project = Path.Combine(directory.FullName, "App.csproj");

        await File.WriteAllTextAsync(project, after, TestContext.Current.CancellationToken);

        return new ProjectSnapshot(project, Encoding.UTF8.GetBytes(before), [Path.Combine(directory.FullName, "IOrderService.cs")]);
    }
}
