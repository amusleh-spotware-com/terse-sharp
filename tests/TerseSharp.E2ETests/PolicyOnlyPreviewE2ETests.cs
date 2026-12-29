namespace TerseSharp.E2ETests;

public sealed class PolicyOnlyPreviewE2ETests : IAsyncLifetime
{
    private const string Policy = """{ "policy": { "bans": { "apis": { "T:System.IO.File": { "message": "inject a file service", "action": "reject" } } } } }""";

    private const string SamplePath = "src/Selection.Core/FileSample.cs";

    private const string Sample = "namespace Selection.Core;\n\npublic static class FileSample\n{\n    public static bool Held(string path) => System.IO.File.Exists(path);\n}\n";

    private const string Refusal = "WARNING would be rolled back by policy  ";

    private const string Steer = "\nNOTE only the policy verdict needed? allowErrors=true beside dryRun=true skips this compile";

    private readonly string root = Path.Combine(TerseServerFixture.RepositoryRoot, "artifacts", "e2e-policyonly-" + Guid.NewGuid().ToString("N"));

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution"), root);
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Policy, TestContext.Current.CancellationToken);

        server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "SelectionSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_GATE_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    [Fact]
    public async Task WriteText_DryRunWithAllowErrors_AnswersThePolicyVerdictWithoutCompilingAnyProject()
    {
        var alone = await PreviewAsync(allowErrors: true);
        var compiled = await PreviewAsync(allowErrors: false);

        Assert.Contains(Refusal, alone, StringComparison.Ordinal);
        Assert.Contains("FileSample.cs:5", alone, StringComparison.Ordinal);
        Assert.Contains(" gate=none projects=0", alone, StringComparison.Ordinal);
        Assert.DoesNotContain(Steer, alone, StringComparison.Ordinal);
        Assert.Contains(Refusal, compiled, StringComparison.Ordinal);
        Assert.Contains(" gate=dependents projects=2" + Steer, compiled, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, SamplePath)));
    }

    private Task<string> PreviewAsync(bool allowErrors) => server.CallAsync(
        "write_text",
        new Dictionary<string, object?> { ["path"] = SamplePath, ["content"] = Sample, ["dryRun"] = true, ["allowErrors"] = allowErrors },
        TestContext.Current.CancellationToken);
}
