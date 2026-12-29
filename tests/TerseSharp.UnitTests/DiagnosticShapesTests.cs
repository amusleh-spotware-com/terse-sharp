using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class DiagnosticShapesTests
{
    private const string Collision = "/usr/share/dotnet/sdk/NuGet.targets(200,5): error : The file '/work/obj/App.csproj.nuget.g.props' already exists. [/work/App.slnx]";

    [Theory]
    [InlineData(Collision)]
    [InlineData("App.csproj(6,5): error : The file already exists.")]
    [InlineData("/work/App.csproj : error : The restore failed.")]
    [InlineData("MSBUILD : error : The logger failed.")]
    [InlineData("EXEC : error : no such tool [/work/App.csproj::TargetFramework=net11.0]")]
    public void Diagnostics_ForAnErrorWithoutACode_ListsIt(string line)
    {
        var diagnostics = DotnetRunner.Diagnostics("Determining projects to restore...\r\n" + line + "\r\n\r\nBuild FAILED.\r\n    " + line + "\r\n");

        Assert.Equal([line], diagnostics.Errors);
        Assert.Empty(diagnostics.Warnings);
    }

    [Theory]
    [InlineData("    1 Error(s)")]
    [InlineData("Build FAILED with an error : see the log")]
    [InlineData("attempt (3): error : timed out")]
    [InlineData("step 3 : error : expected by the test")]
    [InlineData("warning : an error : in the text")]
    public void Diagnostics_ForOrdinaryOutputNamingAnError_ListsNothing(string line)
    {
        var diagnostics = DotnetRunner.Diagnostics(line + "\n");

        Assert.Empty(diagnostics.Errors);
        Assert.Empty(diagnostics.Warnings);
    }

    [Fact]
    public void RenderBuild_ForAnErrorWithoutACode_CountsItAndDropsTheOutputTail()
    {
        var text = DotnetRunner.RenderBuild("App.slnx", "/work", new ProcessRun(1, Collision, 120), verbose: false);

        Assert.StartsWith("1 diagnostics", text, StringComparison.Ordinal);
        Assert.Contains("NuGet.targets(200,5): error : The file", text, StringComparison.Ordinal);
        Assert.DoesNotContain("no error-severity diagnostic", text, StringComparison.Ordinal);
    }
}
