using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UnrestoredTestScopeTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-scope-").FullName;

    [Theory]
    [InlineData("xunit.v3", "test")]
    [InlineData("NUnit", "test")]
    [InlineData("MSTest", "test")]
    [InlineData("Microsoft.NET.Test.Sdk", "test")]
    [InlineData("xunit.analyzers", "src")]
    [InlineData("Newtonsoft.Json", "src")]
    public async Task Of_ForAProjectNeverRestored_ReadsThePackagesItDeclares(string package, string expected)
    {
        var path = Path.Combine(root, "Fresh.csproj");

        await File.WriteAllTextAsync(
            path,
            $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include="{package}" /></ItemGroup></Project>""",
            TestContext.Current.CancellationToken);

        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Fresh", "Fresh", LanguageNames.CSharp, filePath: path));

        Assert.Equal(expected, TestScope.Of(project));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
