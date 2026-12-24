namespace TerseSharp.E2ETests;

public sealed class DerivationScopeE2ETests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FindImplementations_OnAColdLoad_CompilesOnlyTheProjectsWhoseBaseListsNameTheType()
    {
        var root = await SelectionCopyAsync();

        var answer = await ColdImplementationsAsync(root);

        Assert.StartsWith("1 implementations", answer, StringComparison.Ordinal);
        Assert.Contains("T:Selection.Core.Circle", answer, StringComparison.Ordinal);
        Assert.Contains("(1 more of 3 projects, 1 compiled now)", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_OnAColdLoad_StillFindsATypeAnotherProjectDerivesThroughAnAlias()
    {
        var root = await SelectionCopyAsync();
        await File.WriteAllTextAsync(
            Path.Combine(root, "tests", "Selection.Core.Tests", "Square.cs"),
            "using Contract = Selection.Core.IShape;\n\nnamespace Selection.CoreTests;\n\npublic sealed class Square : Contract;\n",
            Token);

        var answer = await ColdImplementationsAsync(root);

        Assert.StartsWith("2 implementations", answer, StringComparison.Ordinal);
        Assert.Contains("T:Selection.Core.Circle", answer, StringComparison.Ordinal);
        Assert.Contains("T:Selection.CoreTests.Square", answer, StringComparison.Ordinal);
        Assert.Contains("(2 more of 3 projects, 2 compiled now)", answer, StringComparison.Ordinal);
    }

    private static async Task<string> SelectionCopyAsync()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-derivation-" + Guid.NewGuid().ToString("N"));

        TerseTempSolution.Copy(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution"), root);
        await File.WriteAllTextAsync(
            Path.Combine(root, "src", "Selection.Core", "IShape.cs"),
            "namespace Selection.Core;\n\npublic interface IShape;\n\npublic sealed class Circle : IShape;\n",
            Token);

        return root;
    }

    private static async Task<string> ColdImplementationsAsync(string root)
    {
        var server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "SelectionSolution.slnx")],
            Token);

        try
        {
            await server.CallAsync("load_workspace", new() { ["reload"] = true }, Token);

            return await server.CallAsync("find_implementations", new() { ["symbolId"] = "T:Selection.Core.IShape" }, Token);
        }
        finally
        {
            await server.StopAsync();
            Directory.Delete(root, recursive: true);
        }
    }
}
