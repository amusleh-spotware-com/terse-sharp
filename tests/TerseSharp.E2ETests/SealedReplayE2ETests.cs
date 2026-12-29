namespace TerseSharp.E2ETests;

[Collection(nameof(PolicySolutionCollection))]
public sealed class SealedReplayE2ETests : IAsyncLifetime
{
    private const string Probe = "src/Fixture.Policy/SealedReplayProbe.cs";

    private const string Open = "namespace Fixture.Policy;\n\npublic class SealedReplayProbe\n{\n    public int Total() => 1;\n}\n";

    private static readonly string PolicyRoot =
        Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "PolicySolution");

    private static readonly string ProbePath = Path.Combine(PolicyRoot, Probe);

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync() =>
        server = await TerseServerProcess.StartAsync(
            PolicyRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(PolicyRoot, "PolicySolution.slnx")],
            TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => server.StopAsync();

    [Fact]
    public async Task WriteText_RefusedOnlyForAnOpenClass_LandsItSealedWithTheTokenAlone()
    {
        try
        {
            var rejected = await WrittenAsync(new() { ["path"] = Probe, ["content"] = Open });

            Assert.Contains("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
            Assert.Contains("TERSE151", rejected, StringComparison.Ordinal);
            Assert.False(File.Exists(ProbePath));

            string[] lines = rejected.TrimEnd().Split('\n');
            Assert.StartsWith("retryWith=", lines[^1], StringComparison.Ordinal);
            Assert.Equal("the token holds the same edit with sealed added to every class named above, so retryWith alone lands it sealed", lines[^2].TrimEnd());

            var landed = await WrittenAsync(new() { ["retryWith"] = lines[^1]["retryWith=".Length..].Trim() });

            Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
            Assert.Equal(
                Open.Replace("public class", "public sealed class", StringComparison.Ordinal),
                (await File.ReadAllTextAsync(ProbePath, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(ProbePath);
        }
    }

    private Task<string> WrittenAsync(Dictionary<string, object?> arguments) =>
        server.CallAsync("write_text", arguments, TestContext.Current.CancellationToken);
}
