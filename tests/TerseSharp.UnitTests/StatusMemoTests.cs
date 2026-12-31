using Microsoft.CodeAnalysis;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class StatusMemoTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WidestSource_AfterAnotherFileGrows_NamesThatFile(bool isWatching)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        if (isWatching)
            loaded.Sync.Watching();

        var before = WidestSource.Of(loaded.Workspace);
        var path = loaded.Workspace.Solution.Projects.SelectMany(static project => project.Documents).Select(static document => document.FilePath).OfType<string>().First(file => !string.Equals(file, before?.FilePath, StringComparison.Ordinal) && file.StartsWith(loaded.Files.ProjectDirectory, StringComparison.Ordinal) && !file.Contains("obj", StringComparison.Ordinal));

        Assert.NotNull(before);
        Assert.Equal(before.Id, WidestSource.Of(loaded.Workspace)?.Id);

        await File.AppendAllTextAsync(path, "\n// " + new string('x', 200_000), Token);
        await loaded.SyncAsync(path, Token);

        Assert.Equal(path, WidestSource.Of(loaded.Workspace)?.FilePath);
    }

    [Fact]
    public async Task PhaseMemo_ForAnUnchangedSolution_RepeatsTheReading_AndMeasuresAgainAfterAnEditOrAMinute()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        loaded.Sync.Watching();

        var clock = new MovedClock(DateTimeOffset.UnixEpoch);
        var first = await PhaseMemo.OfAsync(loaded.Workspace, clock, Token);

        Assert.Equal(first, await PhaseMemo.OfAsync(loaded.Workspace, clock, Token));

        await File.AppendAllTextAsync(loaded.Files.OrderServicePath, "\n// edited", Token);
        await loaded.SyncAsync(loaded.Files.OrderServicePath, Token);

        var edited = await PhaseMemo.OfAsync(loaded.Workspace, clock, Token);
        clock.Advance(TimeSpan.FromSeconds(61));
        var later = await PhaseMemo.OfAsync(loaded.Workspace, clock, Token);

        Assert.NotEqual(first, edited);
        Assert.NotEqual(edited, later);
    }

    [Fact]
    public async Task RestoreMemo_AfterTheAssetsFileIsDeleted_NamesTheProjectAgain()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var assets = Path.Combine(loaded.Files.ProjectDirectory, "obj", "project.assets.json");

        loaded.Sync.Watching();
        Assert.Contains(loaded.Files.ProjectPath, UnrestoredProjects.Find(loaded.Workspace));

        Directory.CreateDirectory(Path.Combine(loaded.Files.ProjectDirectory, "obj"));
        await File.WriteAllTextAsync(assets, "{}", Token);
        Assert.DoesNotContain(loaded.Files.ProjectPath, UnrestoredProjects.Find(loaded.Workspace));

        loaded.Sync.Notice(assets);
        Assert.DoesNotContain(loaded.Files.ProjectPath, UnrestoredProjects.Find(loaded.Workspace));

        File.Delete(assets);
        loaded.Sync.Notice(assets);
        Assert.Contains(loaded.Files.ProjectPath, UnrestoredProjects.Find(loaded.Workspace));
    }

    [Fact]
    public async Task ReferencedType_AfterTheSolutionDeclaresTheSameName_AnswersTheDeclaration()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        loaded.Sync.Watching();

        var referenced = await ResolvedAsync(loaded.Workspace);
        var repeated = await ResolvedAsync(loaded.Workspace);

        Assert.True(referenced.DeclaringSyntaxReferences.IsEmpty);
        Assert.Same(referenced, repeated);

        await File.AppendAllTextAsync(loaded.Files.OrderServicePath, "\npublic static class MemoryExtensions { }\n", Token);
        await loaded.SyncAsync(loaded.Files.OrderServicePath, Token);

        Assert.False((await ResolvedAsync(loaded.Workspace)).DeclaringSyntaxReferences.IsEmpty);
    }

    private static async Task<ISymbol> ResolvedAsync(LoadedWorkspace workspace) =>
        (await SymbolLookup.ResolveNotedAsync(workspace, "MemoryExtensions", null, Token, typesOnly: true, referenced: true)).Symbol.Value!;
}
