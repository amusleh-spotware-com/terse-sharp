using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class BuildHostRetryTests
{
    private const string Source = "namespace Fixture.Trading;\n\npublic sealed class Retried;\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TryApplyAsync_WhereTheProjectGlobsItsSources_NeverAsksTheBuildHost()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Target(loaded);
        var project = await File.ReadAllBytesAsync(loaded.Files.ProjectPath, Token);
        var stamp = File.GetLastWriteTimeUtc(loaded.Files.ProjectPath);

        loaded.Workspace.BeforeAttempt = () => Dropped(drop: true);

        Assert.True(await AddedAsync(loaded, path));
        Assert.Equal(Source, await File.ReadAllTextAsync(path, Token));
        Assert.Single(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        Assert.Equal(project, await File.ReadAllBytesAsync(loaded.Files.ProjectPath, Token));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(loaded.Files.ProjectPath));
        Assert.True(await RewrittenAsync(loaded, path));
        Assert.Equal(Source + "// Rewritten\n", await File.ReadAllTextAsync(path, Token));
        Assert.Equal("reverted the last change", await loaded.Workspace.UndoAsync(Token));
        Assert.Equal(Source, await File.ReadAllTextAsync(path, Token));
    }

    [Fact]
    public async Task TryApplyAsync_WhereTheNewFileCannotBeWritten_AddsNothing()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "OrderService.cs", "Retried.cs");

        Assert.False(await AddedAsync(loaded, path));
        Assert.Empty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        Assert.True(await AddedAsync(loaded, Target(loaded)));
    }

    [Fact]
    public async Task TryApplyAsync_WhenTheBuildHostDropsTheFirstAttempt_AddsTheFileOnceAndListsItOnce()
    {
        using var loaded = await ListingAsync();
        var path = Target(loaded);
        var attempts = 0;
        loaded.Workspace.BeforeAttempt = () => Dropped(++attempts is 1);

        Assert.True(await AddedAsync(loaded, path));
        Assert.Equal(2, attempts);
        Assert.Equal(Source, await File.ReadAllTextAsync(path, Token));
        Assert.Single(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
        Assert.Equal(1, (await File.ReadAllTextAsync(loaded.Files.ProjectPath, Token)).AsSpan().Count("Retried.cs"));
    }

    [Fact]
    public async Task TryApplyAsync_WhenTheBuildHostDropsBothAttempts_ThrowsAndAddsNothing()
    {
        using var loaded = await ListingAsync();
        var path = Target(loaded);
        var attempts = 0;
        loaded.Workspace.BeforeAttempt = () => Dropped(++attempts > 0);

        await Assert.ThrowsAsync<AggregateException>(() => AddedAsync(loaded, path));

        Assert.Equal(2, attempts);
        Assert.False(File.Exists(path));
        Assert.Empty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path));
    }

    [Fact]
    public async Task TryApplyAsync_WhenTheFileReachedDiskBeforeTheDrop_IsNotAppliedAgain()
    {
        using var loaded = await ListingAsync();
        var path = Target(loaded);
        var attempts = 0;
        loaded.Workspace.BeforeAttempt = () =>
        {
            File.WriteAllText(path, Source);
            Dropped(++attempts > 0);
        };

        await Assert.ThrowsAsync<AggregateException>(() => AddedAsync(loaded, path));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public void Once_AfterADroppedCall_RunsAgainOnlyWhereNothingChanged()
    {
        Assert.Equal(2, Attempts(new RemoteInvocationException("the pipe is broken"), untouched: true));
        Assert.Equal(1, Attempts(new RemoteInvocationException("the pipe is broken"), untouched: false));
    }

    [Fact]
    public void Once_ForAFailureARetryCannotCure_RunsOnce()
    {
        Assert.Equal(1, Attempts(new IOException("locked"), untouched: true));
        Assert.Equal(1, Attempts(new RemoteInvocationException("A compatible .NET SDK was not found."), untouched: true));
    }

    private static int Attempts(Exception failure, bool untouched)
    {
        var attempts = 0;

        Assert.Throws(failure.GetType(), () =>
        {
            BuildHostRetry.Once(
                () =>
                {
                    attempts++;

                    throw failure;
                },
                () => untouched);
        });

        return attempts;
    }

    private static void Dropped(bool drop)
    {
        if (drop)
            throw new AggregateException(new RemoteInvocationException("the pipe is broken"));
    }

    internal static async Task<TemporaryWorkspace> ListingAsync()
    {
        var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = await File.ReadAllTextAsync(loaded.Files.ProjectPath, Token);

        await File.WriteAllTextAsync(loaded.Files.ProjectPath, project.Replace("</Project>", "<PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include=\"OrderService.cs\" /></ItemGroup></Project>", StringComparison.Ordinal), Token);
        await loaded.ReloadAsync(Token);

        return loaded;
    }

    private static async Task<bool> RewrittenAsync(TemporaryWorkspace loaded, string path)
    {
        var id = loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path).Single();

        loaded.Workspace.BeforeAttempt = null;

        return await loaded.Workspace.TryApplyAsync(loaded.Workspace.Solution.WithDocumentText(id, SourceText.From(Source + "// Rewritten\n")), [id], Token);
    }

    private static string Target(TemporaryWorkspace loaded) => Path.Combine(loaded.Files.ProjectDirectory, "Retried.cs");

    private static async Task<bool> AddedAsync(TemporaryWorkspace loaded, string path)
    {
        var added = loaded.Workspace.Solution.Projects.Single().AddDocument("Retried.cs", Source, filePath: path);

        return await loaded.Workspace.TryApplyAsync(added.Project.Solution, [added.Id], Token);
    }

    private sealed class RemoteInvocationException(string message) : Exception(message);
}
