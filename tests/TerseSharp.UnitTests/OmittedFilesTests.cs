using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OmittedFilesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LookupNoteAsync_WhenTheEvaluationOutlastsItsBudget_SaysWhatWasNotChecked()
    {
        using var loaded = await LinkingAsync("""<ItemGroup Condition="'$(Configuration)' == 'Release'"><Compile Include="$(Nowhere)/Only.cs" Link="Only.cs" /></ItemGroup>""");
        var scope = await ScopeAsync(loaded);

        Assert.Equal(
            "NOTE files that a project links through a property were not checked: MSBuild took over 5 s or did not evaluate; ask again to go on",
            await OmittedFiles.LookupNoteAsync(scope with { Budget = TimeSpan.Zero }, Token));
        Assert.Null(await OmittedFiles.LookupNoteAsync(scope with { Budget = TimeSpan.FromMinutes(1) }, Token));
    }

    [Fact]
    public async Task LookupNoteAsync_ForAnImportThatDoesNotParse_NamesTheFile()
    {
        using var loaded = await LinkingAsync(
            """<Import Project="Broken.projitems" Condition="'$(Configuration)' == 'Release'" />""",
            ("src/Fixture.Trading/Broken.projitems", "<Project>"));

        Assert.Equal(
            "NOTE files that " + Path.Combine("src", "Fixture.Trading", "Broken.projitems") + " links were not checked: it did not open or parse",
            await OmittedFiles.LookupNoteAsync(await ScopeAsync(loaded), Token));
    }

    [Fact]
    public async Task LookupNoteAsync_OnceTheProjectWasEvaluated_ReadsTheValueThatReplacesADefault()
    {
        using var loaded = await LinkingAsync(
            """<PropertyGroup><Flavor Condition="'$(Flavor)' == ''">Usual</Flavor></PropertyGroup><ItemGroup Condition="'$(Configuration)' == 'Release'"><Compile Include="../../Shared/$(Flavor)/Impl.cs" Link="Impl.cs" /></ItemGroup>""",
            ("src/Fixture.Trading/obj/Fixture.Trading.csproj.flavor.props", "<Project><PropertyGroup><Flavor>Real</Flavor></PropertyGroup></Project>"),
            ("Shared/Usual/Impl.cs", "class Usual { OrderService? held; }"),
            ("Shared/Real/Impl.cs", "class Real { OrderService? held; }"));
        var scope = await ScopeAsync(loaded);
        var real = Path.Combine("Shared", "Real", "Impl.cs") + ":1";

        Assert.DoesNotContain(real, await OmittedFiles.LookupNoteAsync(scope, Token), StringComparison.Ordinal);

        await ConfigurationBuilds.LinkedAsync([.. loaded.Workspace.Solution.Projects], loaded.Workspace.Load.Axes, TimeSpan.FromMinutes(1), Token);

        Assert.Contains(real, await OmittedFiles.LookupNoteAsync(scope, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookupNoteAsync_ForAFileWrittenAfterTheLoad_SaysTheNextCallReadsItAndThatCallDoes()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        await WrittenAsync(loaded, "src/Fixture.Trading/Late.cs", "namespace Fixture.Trading;\n\npublic sealed class Late { public OrderService? Held { get; init; } }\n");

        Assert.Equal(
            "HEURISTIC 1 line(s) name OrderService in a file written after this load: " + Path.Combine("src", "Fixture.Trading", "Late.cs") + ":3 - not read yet, the next call reads it",
            await OmittedFiles.LookupNoteAsync(await ScopeAsync(loaded), Token));
        Assert.True(await loaded.SyncAsync(null, Token));

        await loaded.ReloadAsync(Token);

        Assert.Null(await OmittedFiles.LookupNoteAsync(await ScopeAsync(loaded), Token));
    }

    [Fact]
    public async Task LookupNoteAsync_ForAnOmittedFileDatedInTheFuture_NeverAsksForAReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        await WrittenAsync(loaded, "src/Fixture.Trading/Skewed.cs", "namespace Fixture.Trading;\n\npublic sealed class Skewed { public OrderService? Held { get; init; } }\n");
        File.SetLastWriteTimeUtc(Path.Combine(loaded.Files.Root, "src", "Fixture.Trading", "Skewed.cs"), new DateTime(2090, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.StartsWith("HEURISTIC 1 line(s) name OrderService in a file no loaded project compiles: ", await OmittedFiles.LookupNoteAsync(await ScopeAsync(loaded), Token), StringComparison.Ordinal);
        Assert.False(await loaded.SyncAsync(null, Token));
    }

    private static async Task<TemporaryWorkspace> LinkingAsync(string linking, params (string Path, string Content)[] files)
    {
        var loaded = await TemporaryWorkspace.OpenAsync(Token);

        foreach (var (path, content) in files)
            await WrittenAsync(loaded, path, content);

        await WrittenAsync(loaded, "src/Fixture.Trading/Fixture.Trading.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>""" + linking + "</Project>");
        await loaded.ReloadAsync(Token);

        return loaded;
    }

    private static async Task WrittenAsync(TemporaryWorkspace loaded, string relative, string content)
    {
        var path = Path.Combine(loaded.Files.Root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, Token);
    }

    private static async Task<OmittedScope> ScopeAsync(TemporaryWorkspace loaded)
    {
        var solution = loaded.Workspace.Solution;
        var compilation = await solution.Projects.Single().GetCompilationAsync(Token);

        return new(loaded.Workspace, solution, InactiveReach.Of(solution, compilation!.GetTypeByMetadataName("Fixture.Trading.OrderService")!, null));
    }
}
