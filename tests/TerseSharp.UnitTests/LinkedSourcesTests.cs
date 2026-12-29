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

        var sources = await LinkedSources.OfAsync(Path.Combine(root, "Demo", "Demo.csproj"), TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Items/Item.cs", "Shared/Only.cs", "Wild/Deep/Found.cs"],
            sources.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private async Task WrittenAsync(string relative, string content)
    {
        var path = Path.Combine(root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
    }
}
