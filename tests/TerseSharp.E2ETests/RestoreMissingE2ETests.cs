namespace TerseSharp.E2ETests;

public sealed class RestoreMissingE2ETests : IAsyncLifetime
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-e2e-unrestored-").FullName;

    private TerseServerProcess server = null!;

    private string Fresh => Path.Combine(root, "fresh");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(Fresh, ".git"));
        await File.WriteAllTextAsync(Path.Combine(Fresh, "Fresh.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Fresh, "Order.cs"), "namespace Fresh;\n\npublic sealed class Order;\n", TestContext.Current.CancellationToken);

        server = await TerseServerProcess.StartAsync(
            Fresh,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all"],
            new Dictionary<string, string> { ["TERSE_UPDATE"] = "0", ["TERSE_HOME"] = root },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    [Fact]
    public async Task LoadWorkspace_OnAProjectNeverRestored_NamesItAndSaysToBuildThenReload()
    {
        var text = await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(Fresh, "Fresh.csproj") }, TestContext.Current.CancellationToken);

        Assert.Contains("restore=missing in 1 project(s): Fresh.csproj", text, StringComparison.Ordinal);
        Assert.Contains("build once, then load_workspace reload=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_OnARestoredProject_SaysNothingAboutRestore()
    {
        Directory.CreateDirectory(Path.Combine(Fresh, "obj"));
        await File.WriteAllTextAsync(Path.Combine(Fresh, "obj", "project.assets.json"), "{}", TestContext.Current.CancellationToken);

        var text = await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(Fresh, "Fresh.csproj"), ["reload"] = true }, TestContext.Current.CancellationToken);

        Assert.Contains("Fresh.csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=missing", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_WithTheArtifactsLayout_LooksForTheAssetsWhereThatLayoutPutsThem()
    {
        await File.WriteAllTextAsync(Path.Combine(Fresh, "Directory.Build.props"), "<Project><PropertyGroup><UseArtifactsOutput>true</UseArtifactsOutput></PropertyGroup></Project>", TestContext.Current.CancellationToken);

        var arguments = new Dictionary<string, object?> { ["path"] = Path.Combine(Fresh, "Fresh.csproj"), ["reload"] = true };
        var before = await server.CallAsync("load_workspace", arguments, TestContext.Current.CancellationToken);

        Directory.CreateDirectory(Path.Combine(Fresh, "artifacts", "obj", "Fresh"));
        await File.WriteAllTextAsync(Path.Combine(Fresh, "artifacts", "obj", "Fresh", "project.assets.json"), "{}", TestContext.Current.CancellationToken);

        var done = await server.CallAsync("workspace_status", [], TestContext.Current.CancellationToken);
        var after = await server.CallAsync("load_workspace", arguments, TestContext.Current.CancellationToken);

        Assert.Contains("restore=missing in 1 project(s): Fresh.csproj - no project.assets.json", before, StringComparison.Ordinal);
        Assert.Contains("restore=done since load in 1 project(s): Fresh.csproj", done, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=", after, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<UseArtifactsOutput>true</UseArtifactsOutput>", "artifacts/obj/Fresh")]
    [InlineData("<ArtifactsPath>$(MSBuildThisFileDirectory)out</ArtifactsPath>", "out/obj/Fresh")]
    [InlineData("<BaseIntermediateOutputPath>$(MSBuildThisFileDirectory)elsewhere/</BaseIntermediateOutputPath>", "elsewhere")]
    [InlineData("<BaseIntermediateOutputPath>obj/Fresh/</BaseIntermediateOutputPath>", "obj/Fresh")]
    public async Task LoadWorkspace_WithAnOldAssetsFileLeftInObj_ReportsTheNewLayoutMissingUntilItIsRestored(string property, string folder)
    {
        await WriteAssetsAsync("obj");
        await File.WriteAllTextAsync(Path.Combine(Fresh, "Directory.Build.props"), "<Project><PropertyGroup>" + property + "</PropertyGroup></Project>", TestContext.Current.CancellationToken);

        var arguments = new Dictionary<string, object?> { ["path"] = Path.Combine(Fresh, "Fresh.csproj"), ["reload"] = true };
        var before = await server.CallAsync("load_workspace", arguments, TestContext.Current.CancellationToken);
        var waiting = await server.CallAsync("workspace_status", [], TestContext.Current.CancellationToken);

        await WriteAssetsAsync(folder);

        var done = await server.CallAsync("workspace_status", [], TestContext.Current.CancellationToken);
        var after = await server.CallAsync("load_workspace", arguments, TestContext.Current.CancellationToken);

        Assert.Contains("restore=missing in 1 project(s): Fresh.csproj", before, StringComparison.Ordinal);
        Assert.Contains("restore=missing in 1 project(s): Fresh.csproj", waiting, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=done", waiting, StringComparison.Ordinal);
        Assert.Contains("restore=done since load in 1 project(s): Fresh.csproj", done, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_WhenOnlyTheIntermediateOutputMoved_StillFindsTheAssetsInObj()
    {
        await WriteAssetsAsync("obj");
        await File.WriteAllTextAsync(Path.Combine(Fresh, "Directory.Build.props"), "<Project><PropertyGroup><IntermediateOutputPath>build/tmp/</IntermediateOutputPath></PropertyGroup></Project>", TestContext.Current.CancellationToken);

        var text = await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(Fresh, "Fresh.csproj"), ["reload"] = true }, TestContext.Current.CancellationToken);

        Assert.Contains("Fresh.csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=", text, StringComparison.Ordinal);
    }

    private async Task WriteAssetsAsync(string folder)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Fresh, folder)).FullName;

        await File.WriteAllTextAsync(Path.Combine(directory, "project.assets.json"), "{}", TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WorkspaceStatus_OnAProjectNeverRestored_NamesItAndOnceItsAssetsAppearSaysToReload()
    {
        var project = Path.Combine(Fresh, "Fresh.csproj");

        await server.CallAsync("load_workspace", new() { ["path"] = project }, TestContext.Current.CancellationToken);

        var before = await server.CallAsync("workspace_status", [], TestContext.Current.CancellationToken);

        Directory.CreateDirectory(Path.Combine(Fresh, "obj"));
        await File.WriteAllTextAsync(Path.Combine(Fresh, "obj", "project.assets.json"), "{}", TestContext.Current.CancellationToken);

        var after = await server.CallAsync("workspace_status", [], TestContext.Current.CancellationToken);

        Assert.Contains("restore=missing in 1 project(s): Fresh.csproj", before, StringComparison.Ordinal);
        Assert.DoesNotContain("restore=missing", after, StringComparison.Ordinal);
        Assert.Contains("restore=done since load in 1 project(s): Fresh.csproj", after, StringComparison.Ordinal);
        Assert.Contains("load_workspace reload=true picks them up", after, StringComparison.Ordinal);
    }
}
