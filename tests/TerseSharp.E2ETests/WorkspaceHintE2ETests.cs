namespace TerseSharp.E2ETests;

public sealed class WorkspaceHintE2ETests
{
    [Fact]
    public async Task AHintNamingACheckoutThatIsNotLoaded_IsRefusedInsteadOfAnsweredByOneWhoseNameStartsAlike()
    {
        var root = Directory.CreateTempSubdirectory("terse-hint-").FullName;
        var twelve = await CheckoutAsync(root, "fix-12", "Only12");
        var longer = await CheckoutAsync(root, "fix-123", "Only123");
        var server = await TerseServerProcess.StartAsync(root, [TerseServerFixture.ServerAssemblyPath(), "serve", "--workspace", longer], TestContext.Current.CancellationToken);

        try
        {
            var folder = Path.GetDirectoryName(Path.GetDirectoryName(twelve))!;
            var searched = await SearchedAsync(server, "fix-12");
            var byFolder = await SearchedAsync(server, folder);
            var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Worker.Run", ["newName"] = "Execute", ["workspace"] = "fix-12" }, TestContext.Current.CancellationToken);

            Assert.All([searched, byFolder, renamed], text => Assert.StartsWith("ERROR WorkspaceNotFound: no loaded workspace matches '", text, StringComparison.Ordinal));
            Assert.All([searched, byFolder, renamed], text => Assert.Contains("load_workspace path=" + twelve, text, StringComparison.Ordinal));
            Assert.All([twelve, longer], solution => Assert.Contains("Run(int count)", File.ReadAllText(Source(solution, "Worker.cs")), StringComparison.Ordinal));

            foreach (var hint in new[] { "fix-123", Path.GetDirectoryName(longer)!, Path.GetDirectoryName(Path.GetDirectoryName(longer))!, "fix-123/src", longer })
                Assert.Contains("T:Demo.Only123", await SearchedAsync(server, hint), StringComparison.Ordinal);

            await server.CallAsync("load_workspace", new() { ["path"] = twelve }, TestContext.Current.CancellationToken);

            Assert.Contains("T:Demo.Only12 ", await SearchedAsync(server, "fix-12"), StringComparison.Ordinal);
            Assert.Contains("T:Demo.Only12 ", await SearchedAsync(server, folder), StringComparison.Ordinal);
            Assert.Contains("T:Demo.Only123", await SearchedAsync(server, "fix-123"), StringComparison.Ordinal);
            Assert.DoesNotContain("not loaded", await server.CallAsync("unload_workspace", new() { ["path"] = folder }, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.StartsWith("ERROR WorkspaceNotFound", await SearchedAsync(server, "fix-12"), StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    private static Task<string> SearchedAsync(TerseServerProcess server, string workspace) =>
        server.CallAsync("search_symbols", new() { ["query"] = "Only", ["workspace"] = workspace }, TestContext.Current.CancellationToken);

    private static string Source(string solution, string file) => Path.Combine(Path.GetDirectoryName(solution)!, "Demo", file);

    private static async Task<string> CheckoutAsync(string root, string name, string type)
    {
        var solution = Path.Combine(root, name, "src", "Demo.slnx");

        Directory.CreateDirectory(Path.Combine(root, name, ".git"));
        Directory.CreateDirectory(Path.Combine(root, name, "src", "Demo"));
        await File.WriteAllTextAsync(solution, "<Solution>\n  <Project Path=\"Demo/Demo.csproj\" />\n</Solution>\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Source(solution, "Demo.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Source(solution, "Worker.cs"), "namespace Demo;\n\npublic class Worker\n{\n    public int Run(int count) => count;\n}\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Source(solution, type + ".cs"), "namespace Demo;\n\npublic class " + type + "\n{\n    public int Call() => new Worker().Run(1);\n}\n", TestContext.Current.CancellationToken);

        return solution;
    }
}
