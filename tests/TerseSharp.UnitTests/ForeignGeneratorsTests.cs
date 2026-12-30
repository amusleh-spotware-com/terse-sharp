using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ForeignGeneratorsTests
{
    [Theory]
    [InlineData(@"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\11.0.0\analyzers\dotnet\cs\System.Text.Json.SourceGeneration.dll", true)]
    [InlineData("/home/me/.nuget/packages/microsoft.aspnetcore.app.ref/8.0.0/analyzers/dotnet/cs/Generator.dll", true)]
    [InlineData("/usr/share/dotnet/sdk/11.0.100/Sdks/Microsoft.NET.Sdk.Razor/source-generators/Microsoft.CodeAnalysis.Razor.Compiler.dll", true)]
    [InlineData("/home/me/.nuget/packages/some.generator/1.0.0/analyzers/dotnet/cs/Some.Generator.dll", false)]
    [InlineData("/home/me/Sdks.Shop/bin/Shop.App.Reference/Shop.Generator.dll", false)]
    [InlineData("", false)]
    public void IsShippedWithTheSdk_ForAnAnalyzersPath_IsTrueOnlyBelowAnSdkOrATargetingPack(string path, bool expected) =>
        Assert.Equal(expected, ForeignGenerators.IsShippedWithTheSdk(path));
}
