namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class PolicyOverridesE2ETests : IAsyncLifetime
{
    private const string Health = "TERSE114";

    private const string AnyError = "ERROR";

    private const string HealthWarning = "WARNING policy  " + Health;

    private const string TestProbe = "tests/Fixture.Trading.Tests/OverrideProbeTests.cs";

    private const string RelaxedProbe = "src/Fixture.Trading/OverrideRelaxed.cs";

    private const string QuietProbe = "src/Fixture.Trading/QuietOverrideRelaxed.cs";

    private const string ProductionProbe = "src/Fixture.Trading/OverrideProbe.cs";

    private const string HomePolicy = """
        {
          "policy": {
            "allowOverride": false,
            "unknownSwitch": true,
            "rules": { "codeHealth": { "action": "reject", "limit": 9 }, "constantLambda": { "action": "reject" } },
            "overrides": [
              { "paths": ["tests/"], "rules": { "codeHealth": { "action": "warn" }, "constantLambda": false } },
              { "paths": ["src/Fixture.Trading/*Relaxed.cs"], "rules": { "codeHealth": { "action": "warn" } } },
              { "paths": ["src/Fixture.Trading/Quiet*Relaxed.cs"], "rules": { "codeHealth": false } }
            ]
          }
        }
        """;

    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-policy-scopes", Guid.NewGuid().ToString("N"));

    private TerseServerProcess policy = null!;

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(home);

        await File.WriteAllTextAsync(Path.Combine(home, ".terse.json"), HomePolicy, TestContext.Current.CancellationToken);

        policy = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx")],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["TERSE_HOME"] = home },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await policy.StopAsync();

        TerseTempSolution.Delete(home);
    }

    [Fact]
    public async Task WriteText_ForAFileNoProjectLoadsUnderAnOverriddenFolder_LandsWithAWarningNamingTheOverride()
    {
        try
        {
            var applied = await WriteAsync(TestProbe, BrainMethodClass("OverrideProbeTests"), dryRun: false);

            Assert.DoesNotContain(AnyError, applied, StringComparison.Ordinal);
            Assert.Contains(HealthWarning, applied, StringComparison.Ordinal);
            Assert.Contains("override=tests/", applied, StringComparison.Ordinal);
            Assert.True(File.Exists(FullPath(TestProbe)));
        }
        finally
        {
            await DeleteAsync(TestProbe);
        }
    }

    [Fact]
    public async Task WriteText_ForAWorkspaceDocumentAnOverrideRelaxes_LandsWithAWarningAndAnalyzeTagsTheOverride()
    {
        try
        {
            var applied = await WriteAsync(RelaxedProbe, BrainMethodClass("OverrideRelaxed"), dryRun: false);
            var analyzed = await CallAsync("analyze", new() { ["path"] = RelaxedProbe, ["ids"] = Health });

            Assert.DoesNotContain(AnyError, applied, StringComparison.Ordinal);
            Assert.Contains(HealthWarning, applied, StringComparison.Ordinal);
            Assert.Contains("override=src/Fixture.Trading/*Relaxed.cs", applied, StringComparison.Ordinal);
            Assert.True(File.Exists(FullPath(RelaxedProbe)));
            Assert.Contains("code health 7.5", analyzed, StringComparison.Ordinal);
            Assert.Contains("override=src/Fixture.Trading/*Relaxed.cs", analyzed, StringComparison.Ordinal);
        }
        finally
        {
            await DeleteAsync(RelaxedProbe);
        }
    }

    [Fact]
    public async Task WriteText_OutsideEveryOverridePath_IsStillRejectedByTheRuleAsConfigured()
    {
        try
        {
            var rejected = await WriteAsync(ProductionProbe, BrainMethodClass("OverrideProbe"), dryRun: false);

            Assert.Contains("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
            Assert.Contains(Health, rejected, StringComparison.Ordinal);
            Assert.DoesNotContain("override=", rejected, StringComparison.Ordinal);
            Assert.False(File.Exists(FullPath(ProductionProbe)));
        }
        finally
        {
            await DeleteAsync(ProductionProbe);
        }
    }

    [Fact]
    public async Task WriteText_DryRunUnderTheMostSpecificOverride_NamesItAsHavingTurnedTheRuleOff()
    {
        try
        {
            var preview = await WriteAsync(QuietProbe, BrainMethodClass("QuietOverrideRelaxed"), dryRun: true);

            Assert.DoesNotContain(AnyError, preview, StringComparison.Ordinal);
            Assert.DoesNotContain(HealthWarning, preview, StringComparison.Ordinal);
            Assert.Contains("NOTE policy override src/Fixture.Trading/Quiet*Relaxed.cs relaxed " + Health, preview, StringComparison.Ordinal);
            Assert.Contains("- rejected without it", preview, StringComparison.Ordinal);
            Assert.False(File.Exists(FullPath(QuietProbe)));
        }
        finally
        {
            await DeleteAsync(QuietProbe);
        }
    }

    [Fact]
    public async Task WriteText_UnderAHomePolicyCarryingAnUnknownKey_NamesTheKeyInsteadOfDroppingIt()
    {
        try
        {
            var applied = await WriteAsync(TestProbe, "namespace Fixture.Trading.Tests;\n\npublic sealed class OverrideProbeTests\n{\n    public int Double(int amount) => amount * 2;\n}\n", dryRun: false);

            Assert.Contains("WARNING terse: policy ignored ", applied, StringComparison.Ordinal);
            Assert.Contains(".terse.json: unknownSwitch - workspace_status lists every known key", applied, StringComparison.Ordinal);
            Assert.DoesNotContain(".terse.json: overrides", applied, StringComparison.Ordinal);
        }
        finally
        {
            await DeleteAsync(TestProbe);
        }
    }

    [Fact]
    public async Task WriteText_WithAConstantLambda_LandsUnderTheFolderThatTurnsTheRuleOffAndIsRejectedElsewhere()
    {
        try
        {
            var rejected = await WriteAsync(ProductionProbe, ConstantLambdaClass("OverrideProbe"), dryRun: false);
            var writtenOnRejection = File.Exists(FullPath(ProductionProbe));
            var applied = await WriteAsync(TestProbe, ConstantLambdaClass("OverrideProbeTests"), dryRun: false);

            Assert.Contains("ERROR PolicyViolation", rejected, StringComparison.Ordinal);
            Assert.Contains("TERSE119", rejected, StringComparison.Ordinal);
            Assert.Contains("a lambda that only returns 5", rejected, StringComparison.Ordinal);
            Assert.False(writtenOnRejection);
            Assert.DoesNotContain(AnyError, applied, StringComparison.Ordinal);
            Assert.DoesNotContain("WARNING policy  TERSE119", applied, StringComparison.Ordinal);
            Assert.Contains("NOTE policy override tests/ relaxed TERSE119", applied, StringComparison.Ordinal);
            Assert.True(File.Exists(FullPath(TestProbe)));
        }
        finally
        {
            await DeleteAsync(ProductionProbe);
            await DeleteAsync(TestProbe);
        }
    }

    private static string ConstantLambdaClass(string name) =>
        "namespace Fixture.Trading;\n\npublic sealed class " + name + "\n{\n    private static int Read(System.Func<int> source) => source();\n\n    public int Stub() => Read(static () => 5);\n}\n";

    private static string FullPath(string relative) => Path.Combine(TerseServerFixture.FixtureRoot, relative);

    private static string BrainMethodClass(string name)
    {
        var branches = Enumerable.Range(1, 9).Select(index => string.Create(CultureInfo.InvariantCulture, $"        if (amount == {index}) total += {index};"));
        var statements = Enumerable.Range(0, 70).Select(index => string.Create(CultureInfo.InvariantCulture, $"        total += amount * {index};"));

        return "namespace Fixture.Trading;\n\npublic sealed class " + name + "\n{\n    public int Brain(int amount)\n    {\n        var total = 0;\n"
            + string.Join('\n', branches.Concat(statements))
            + "\n        return total;\n    }\n}\n";
    }

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        policy.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    private async Task<string> WriteAsync(string path, string content, bool dryRun)
    {
        var text = string.Empty;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            text = await CallAsync("write_text", new() { ["path"] = path, ["content"] = content, ["force"] = true, ["dryRun"] = dryRun });

            if (!text.StartsWith("ERROR Transient", StringComparison.Ordinal))
                break;

            await DeleteAsync(path);
        }

        return text;
    }

    private async Task DeleteAsync(string path)
    {
        if (File.Exists(FullPath(path)))
            await CallAsync("write_text", new() { ["path"] = path, ["delete"] = true, ["force"] = true });
    }
}
