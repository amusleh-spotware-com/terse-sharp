using TerseSharp.Core;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class LinkedSolutionE2ETests : IDisposable
{
    private readonly string scratch = Directory.CreateTempSubdirectory("terse-e2e-linked-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => TerseTempSolution.Delete(scratch);

    [Fact]
    public async Task Build_OfASolutionBehindALinkedFolder_RunsOnTheRealPathAndNamesFilesFromTheOpenedRoot()
    {
        var real = Path.Combine(scratch, "real");
        var opened = Path.Combine(scratch, "link", "work");

        TerseTempSolution.Copy(TerseServerFixture.FixtureRoot, Path.Combine(real, "work"));
        Directory.CreateDirectory(Path.Combine(real, "work", ".git"));
        await File.WriteAllTextAsync(Path.Combine(real, "work", "src", "Fixture.Trading", "Unfinished.cs"), "namespace Fixture.Trading;\n\npublic sealed class Unfinished : Missing;\n", Token);
        Link(Path.Combine(scratch, "link"), real);

        var text = await BuiltAsync(opened);
        var target = PathBoundary.RealDirectory(Path.Combine(real, "work"));
        var command = Assert.Single(text.Split('\n'), line => line.StartsWith("command: dotnet build", StringComparison.Ordinal));

        Assert.Contains(target, command, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\n" + Path.Combine("src", "Fixture.Trading", "Unfinished.cs") + "(3,", text, StringComparison.Ordinal);
        Assert.DoesNotContain(target, text.Replace(command, string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> BuiltAsync(string root)
    {
        var server = await TerseServerProcess.StartAsync(root, [TerseServerFixture.ServerAssemblyPath(), "serve", "--workspace", Path.Combine(root, "FixtureSolution.slnx")], Token);

        try
        {
            return await server.CallAsync("build", [], Token);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static void Link(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("this account may not create a directory symbolic link: " + exception.Message);
        }
    }
}
