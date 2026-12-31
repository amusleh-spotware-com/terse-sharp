using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class SiblingMemoTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NotedAsync_AfterEveryChangeBesideTheSolution_NamesWhatIsThereNow()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var root = loaded.Workspace.Root;
        var folder = Directory.CreateDirectory(Path.Combine(root, "src", "Apart")).FullName;
        var solution = Path.Combine(root, "Wider.slnx");

        Assert.Equal("answer", await NotedAsync(loaded.Workspace));

        await File.WriteAllTextAsync(Path.Combine(folder, "Apart.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />", Token);
        await File.WriteAllTextAsync(Path.Combine(folder, "First.cs"), "class First { }", Token);
        await File.WriteAllTextAsync(solution, "<Solution><Project Path=\"src/Apart/Apart.csproj\" /></Solution>", Token);

        var named = await NotedAsync(loaded.Workspace);

        Assert.Contains("Wider.slnx beside it holds 1 project(s)", named, StringComparison.Ordinal);
        Assert.DoesNotContain("HEURISTIC", named, StringComparison.Ordinal);
        Assert.Equal(named, await NotedAsync(loaded.Workspace));

        await File.WriteAllTextAsync(Path.Combine(folder, "First.cs"), "class First { Sought sought; }", Token);
        Assert.Contains("First.cs:1", await NotedAsync(loaded.Workspace), StringComparison.Ordinal);

        await File.WriteAllTextAsync(Path.Combine(folder, "Second.cs"), "\nclass Second { Sought sought; }", Token);
        Assert.Contains("Second.cs:2", await NotedAsync(loaded.Workspace), StringComparison.Ordinal);

        File.Delete(Path.Combine(folder, "First.cs"));
        Assert.DoesNotContain("First.cs", await NotedAsync(loaded.Workspace), StringComparison.Ordinal);

        File.Delete(solution);
        Assert.Equal("answer", await NotedAsync(loaded.Workspace));
    }

    private static Task<string> NotedAsync(LoadedWorkspace workspace) =>
        SiblingSolutions.NotedAsync(workspace, Task.FromResult("answer"), Token, "Sought");
}
