using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DroppedApplyTests : IDisposable
{
    private const string Text = "namespace Probe;\n\npublic sealed class Moved;\n";

    private readonly string root = Directory.CreateTempSubdirectory("terse-dropped-").FullName;
    private readonly AdhocWorkspace workspace = new();

    [Fact]
    public async Task GuardedAsync_AMoveDroppedBeforeAnyFileChanged_SaysNothingLandedAndThatARetryIsSafe()
    {
        await WriteAsync("Old.cs");

        var rendered = await DroppedAsync("move_type_to_file", static () => Task.CompletedTask);

        Assert.StartsWith("ERROR Transient: RemoteInvocationException: the pipe is broken  landed=none  not landed=New.cs,Old.cs\n", rendered, StringComparison.Ordinal);
        Assert.Contains("it is safe to retry the same call", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GuardedAsync_AMoveDroppedAfterTheNewFileLanded_NamesTheOldFileToDeleteInsteadOfARetry()
    {
        await WriteAsync("Old.cs");

        var rendered = await DroppedAsync("move_type_to_file", () => WriteAsync("New.cs"));

        Assert.Contains("  landed=New.cs  not landed=Old.cs\n", rendered, StringComparison.Ordinal);
        Assert.Contains("Do not retry - delete Old.cs with write_text delete=true force=true", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GuardedAsync_AMoveDroppedBetweenDeletingTheOldFileAndWritingTheNewOne_WritesTheNewOneSoTheTypeIsNotLost()
    {
        await WriteAsync("Old.cs");

        var rendered = await DroppedAsync("move_type_to_file", () => DeletedAsync("Old.cs"));

        Assert.Contains("  landed=New.cs\n", rendered, StringComparison.Ordinal);
        Assert.Contains("Do not retry - call analyze on New.cs", rendered, StringComparison.Ordinal);
        Assert.Equal(Text, await File.ReadAllTextAsync(Path.Combine(root, "New.cs"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GuardedAsync_ARenameWhoseFileMoveWasDropped_NamesMoveTypeToFileBecauseTheOldNameNoLongerResolves()
    {
        await WriteAsync("Old.cs");

        var rendered = await DroppedAsync("rename_symbol", static () => Task.CompletedTask);

        Assert.Contains("call move_type_to_file on the renamed type", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("retry the same call", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GuardedAsync_ADryRunOrAnotherFailure_IsRethrownUntouched()
    {
        await Assert.ThrowsAsync<RemoteInvocationException>(() => DroppedApply.GuardedAsync(
            Move(), new EditOptions("move_type_to_file", DryRun: true, AllowErrors: false), static () => throw new RemoteInvocationException("dropped"), CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => DroppedApply.GuardedAsync(
            Move(), new EditOptions("move_type_to_file", DryRun: false, AllowErrors: false), static () => throw new IOException("locked"), CancellationToken.None));
    }

    public void Dispose()
    {
        workspace.Dispose();
        Directory.Delete(root, recursive: true);
    }

    private async Task<string> DroppedAsync(string tool, Func<Task> landing)
    {
        var result = await DroppedApply.GuardedAsync(
            Move(),
            new EditOptions(tool, DryRun: false, AllowErrors: false),
            async () =>
            {
                await landing();

                throw new RemoteInvocationException("the pipe is broken");
            },
            CancellationToken.None);

        return result.Error!.Render();
    }

    private SolutionChange Move()
    {
        var project = workspace.AddProject("Probe", LanguageNames.CSharp);
        var before = project.AddDocument("Old.cs", Text, filePath: Path.Combine(root, "Old.cs"));
        var added = DocumentId.CreateNewId(project.Id);
        var after = before.Project.Solution.RemoveDocument(before.Id).AddDocument(added, "New.cs", Text, filePath: Path.Combine(root, "New.cs"));

        return new(before.Project.Solution, after, [before.Id, added], root);
    }

    private Task WriteAsync(string name) => File.WriteAllTextAsync(Path.Combine(root, name), Text, TestContext.Current.CancellationToken);

    private Task DeletedAsync(string name)
    {
        File.Delete(Path.Combine(root, name));

        return Task.CompletedTask;
    }

    private sealed class RemoteInvocationException(string message) : Exception(message);
}
