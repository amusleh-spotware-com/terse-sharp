using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LinkedSourcesTests : IDisposable
{
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <Import Project="..\Items\Items.projitems" />
          <ItemGroup Condition="'$(Configuration)' == 'Release'">
            <Compile Include="..\Shared\Only.cs;..\Shared\Missing.cs;$(Unknown)\Only.cs" Link="Only.cs" />
            <Compile Include="$(MSBuildThisFileDirectory)..\Wild\**\*.cs" />
          </ItemGroup>
        </Project>
        """;

    private const string Items = """
        <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <ItemGroup><Compile Include="$(MSBuildThisFileDirectory)Item.cs" /></ItemGroup>
        </Project>
        """;

    private readonly string root = Path.Combine(Path.GetTempPath(), "terse-linked-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task OfAsync_ForAProjectThatLinksFilesFromOtherFolders_NamesTheOnesThatExist()
    {
        await WrittenAsync("Demo/Demo.csproj", Project);
        await WrittenAsync("Items/Items.projitems", Items);
        await WrittenAsync("Items/Item.cs", string.Empty);
        await WrittenAsync("Shared/Only.cs", string.Empty);
        await WrittenAsync("Shared/Other.cs", string.Empty);
        await WrittenAsync("Wild/Deep/Found.cs", string.Empty);
        await WrittenAsync("Wild/obj/Built.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Items/Item.cs", "Shared/Only.cs", "Wild/Deep/Found.cs"],
            linked.Sources.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal));
        Assert.Equal([@"$(Unknown)\Only.cs"], linked.Open);
    }

    [Fact]
    public async Task OfAsync_ForASharedFileThatImportsTheOneAboveIt_FollowsIt()
    {
        await WrittenAsync("Directory.Build.props", """<Project><ItemGroup><Compile Include="$(MSBuildThisFileDirectory)Shared\Only.cs" /></ItemGroup></Project>""");
        await WrittenAsync("Inner/Directory.Build.props", """<Project><Import Project="$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))" /></Project>""");
        await WrittenAsync("Inner/Demo/Demo.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        await WrittenAsync("Shared/Only.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Inner", "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal([Path.Combine(root, "Shared", "Only.cs")], linked.Sources);
        Assert.Empty(linked.Open);
    }

    [Theory]
    [InlineData("<Flavor>Dev</Flavor>", true)]
    [InlineData("<Flavor Condition=\"'$(Flavor)' == ''\">Dev</Flavor>", true)]
    [InlineData("<Folder>Dev</Folder><Flavor>$(Folder)</Flavor>", true)]
    [InlineData("<Flavor>Dev</Flavor><Flavor Condition=\"'$(Configuration)' == 'Release'\">Live</Flavor>", false)]
    [InlineData("<Flavor Condition=\"'$(Configuration)' == 'Release'\">Dev</Flavor>", false)]
    [InlineData("<Flavor>$(Configuration)</Flavor>", false)]
    [InlineData("<Flavor>$(Flavor)Dev</Flavor>", false)]
    [InlineData("<Flavor Condition=\"Exists('$(MSBuildThisFileDirectory)Dev')\">Dev</Flavor>", true)]
    [InlineData("<Flavor Condition=\"Exists('Dev') and '$(IsLive)' == 'true'\">Dev</Flavor>", false)]
    [InlineData("<Flavor>Dev$(Area)</Flavor><Area>Web</Area>", false)]
    public async Task OfAsync_ForAPathThatNeedsAProperty_ReadsOnlyAValueNoConditionCanChange(string properties, bool isRead)
    {
        await WrittenAsync("Directory.Build.props", $"""<Project><PropertyGroup>{properties}</PropertyGroup></Project>""");
        await WrittenAsync("Demo/Demo.csproj", """<Project><ItemGroup><Compile Include="../$(Flavor)/Impl.cs" /></ItemGroup></Project>""");
        await WrittenAsync("Dev/Impl.cs", string.Empty);
        await WrittenAsync("Live/Impl.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal(isRead ? [Path.Combine(root, "Dev", "Impl.cs")] : [], linked.Sources);
        Assert.Equal(isRead ? 0 : 1, linked.Open.Length);
    }

    [Fact]
    public async Task OfAsync_ForAPropertyThatHoldsAList_NamesEveryFileOfIt()
    {
        await WrittenAsync("Demo/Demo.csproj", """<Project><PropertyGroup><LinkedFiles>../Shared/One.cs;../Shared/Two.cs</LinkedFiles></PropertyGroup><ItemGroup><Compile Include="$(LinkedFiles)" /></ItemGroup></Project>""");
        await WrittenAsync("Shared/One.cs", string.Empty);
        await WrittenAsync("Shared/Two.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal([Path.Combine(root, "Shared", "One.cs"), Path.Combine(root, "Shared", "Two.cs")], linked.Sources);
        Assert.Empty(linked.Open);
    }

    [Theory]
    [InlineData("Directory.Packages.props")]
    [InlineData("Demo/Demo.csproj.user")]
    public async Task OfAsync_ForADefaultAnotherSharedFileCanSet_LeavesThePathOpen(string shared)
    {
        await WrittenAsync(shared, """<Project><PropertyGroup Condition="'$(Configuration)' == 'Release'"><Flavor>Live</Flavor></PropertyGroup></Project>""");
        await WrittenAsync("Demo/Demo.csproj", """<Project><PropertyGroup><Flavor Condition="'$(Flavor)' == ''">Dev</Flavor></PropertyGroup><ItemGroup><Compile Include="../$(Flavor)/Impl.cs" /></ItemGroup></Project>""");
        await WrittenAsync("Dev/Impl.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Empty(linked.Sources);
        Assert.Single(linked.Open);
    }

    [Fact]
    public async Task OfAsync_ForASharedImportThatNeedsAProperty_ReadsItWithoutLeavingAnythingOpen()
    {
        await WrittenAsync("Directory.Build.props", """<Project><PropertyGroup><RepoRoot>$(MSBuildThisFileDirectory)</RepoRoot></PropertyGroup><Import Project="$(RepoRoot)eng/Common.props" /></Project>""");
        await WrittenAsync("eng/Common.props", """<Project><ItemGroup><Compile Include="$(RepoRoot)Shared/Only.cs" /></ItemGroup></Project>""");
        await WrittenAsync("Demo/Demo.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        await WrittenAsync("Shared/Only.cs", string.Empty);

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal([Path.Combine(root, "Shared", "Only.cs")], linked.Sources);
        Assert.Empty(linked.Open);
    }

    [Theory]
    [InlineData("$(SharedDir)Items.projitems", true)]
    [InlineData("$([MSBuild]::GetPathOfFileAbove('Common.props'))", true)]
    [InlineData("$(MSBuildToolsPath)\\Microsoft.CSharp.targets", false)]
    [InlineData("$(MSBuildThisFileDirectory)Missing.props", false)]
    public async Task OfAsync_ForAnImportThatNeedsAProperty_LeavesItOpenUnlessItIsShipped(string import, bool isOpen)
    {
        await WrittenAsync("Demo/Demo.csproj", $"""<Project><Import Project="{import}" /></Project>""");

        var linked = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal(isOpen ? [import] : [], linked.Open);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private async Task WrittenAsync(string relative, string content)
    {
        var path = Path.Combine(root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
    }
}
