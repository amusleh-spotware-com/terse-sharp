using System.Globalization;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyGateTests
{
    [Fact]
    public async Task ApplyAsync_WithNoTerseJson_LeavesPolicyOffAndAppliesTheEdit()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.DoesNotContain("policy", result.Value!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApplyAsync_ForAnEditThatIntroducesAViolation_RollsItBackAndNamesTheRuleAndTheFix()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject"}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.PolicyViolation, result.Error!.Code);
        Assert.Contains("TERSE105", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("'Go' is 2 characters", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("fix: ", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("allowPolicy=true", result.Error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForAViolationWithAllowPolicy_AppliesTheEditAndNamesEveryRuleItBypassed()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject"}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: true);

        Assert.True(result.IsOk);
        Assert.Contains("WARNING policy overridden", result.Value!, StringComparison.Ordinal);
        Assert.Contains("TERSE105", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForAViolationWhenTheProjectForbidsOverriding_RefusesTheOverrideAndSaysSo()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject","allowOverride":false}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: true);

        Assert.False(result.IsOk);
        Assert.Contains("allowOverride=false", result.Error!.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithActionWarn_AppliesTheEditAndReportsTheRuleAsAWarning()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"warn"}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.Contains("WARNING policy  TERSE105", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithActionWarn_AnswersTheWarningAndOneLinePerFileInsteadOfTheDiff()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"warn"}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.Contains("WARNING policy  TERSE105", result.Value!, StringComparison.Ordinal);
        Assert.Contains("changedLines=", result.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForAViolationWithAllowPolicy_AnswersTheOverrideAndOneLinePerFileInsteadOfTheDiff()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject"}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: true);

        Assert.True(result.IsOk);
        Assert.Contains("WARNING policy overridden", result.Value!, StringComparison.Ordinal);
        Assert.Contains("changedLines=", result.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithActionWarnAndVerbose_StillReturnsTheDiff()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"warn"}}""");

        var type = await ContainingTypeAsync(workspace);
        var result = await SymbolEditService.AddMemberAsync(
            workspace.Workspace,
            type,
            "public int Go() => 1;",
            new EditOptions("add_member", DryRun: false, AllowErrors: false, Verbose: true),
            TestContext.Current.CancellationToken);

        Assert.True(result.IsOk);
        Assert.Contains("WARNING policy  TERSE105", result.Value!, StringComparison.Ordinal);
        Assert.Contains("@@", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithAMalformedTerseJson_KeepsTheFullResponse()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, "{\"policy\":");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.Contains("could not be read", result.Value!, StringComparison.Ordinal);
        Assert.Contains("@@", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForACleanEditIntoAFileThatAlreadyViolates_DoesNotChargeThePreExistingViolation()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject"}}""");
        Assert.True((await AddAsync(workspace, "public int Go() => 1;", allowPolicy: true)).IsOk);

        var result = await AddAsync(workspace, "public int SecondMember() => 2;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.DoesNotContain("TERSE105", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithTheRuleTurnedOff_AppliesTheSameEditWithNoFinding()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"rules":{"methodNameLength":false}}}""");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.DoesNotContain("TERSE105", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public void Introduced_ForASignatureWidenedOnAMemberThatAlreadyViolated_ChargesNothing()
    {
        PolicyFinding[] before = [Finding("6 parameters", 10)];
        PolicyFinding[] after = [Finding("7 parameters", 10)];

        Assert.Empty(PolicyGate.Introduced(before, after));
    }

    [Fact]
    public void Introduced_ForANewOverloadThatViolatesBesideAnExistingViolator_ChargesTheNewOverloadOnly()
    {
        PolicyFinding[] before = [Finding("8 parameters", 20)];
        PolicyFinding[] after = [Finding("6 parameters", 10), Finding("8 parameters", 22)];

        var introduced = Assert.Single(PolicyGate.Introduced(before, after));

        Assert.Equal(10, introduced.Line);
        Assert.Equal("6 parameters", introduced.Measured);
    }

    [Fact]
    public void Introduced_ForTwoViolatingOverloadsWidenedTogether_ChargesNeither()
    {
        PolicyFinding[] before = [Finding("6 parameters", 10), Finding("8 parameters", 20)];
        PolicyFinding[] after = [Finding("7 parameters", 10), Finding("9 parameters", 20)];

        Assert.Empty(PolicyGate.Introduced(before, after));
    }

    [Fact]
    public async Task ApplyAsync_ForANewOverloadThatViolatesBesideAPreExistingViolator_ChargesTheNewOverload()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject","rules":{"parameterCount":{"action":"reject","limit":5}}}}""");
        Assert.True((await AddAsync(
            workspace,
            "public int Distribute(int first, int second, int third, int fourth, int fifth, int sixth) => first + second + third + fourth + fifth + sixth;",
            allowPolicy: true)).IsOk);

        var result = await AddAsync(
            workspace,
            "public int Distribute(int first, int second, int third, int fourth, int fifth, int sixth, int seventh) => first + second + third + fourth + fifth + sixth + seventh;",
            allowPolicy: false);

        Assert.False(result.IsOk);
        Assert.Equal(TerseErrorCode.PolicyViolation, result.Error!.Code);
        Assert.Contains("TERSE104", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("7 parameters exceeds 5", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteTextAsync_ForcedOntoAFileNoProjectCompilesWhereThePolicyForbidsOverriding_RefusesTheRejectedComment()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var outside = Path.Combine(Path.GetTempPath(), "terse-loose-" + Guid.NewGuid().ToString("N"));
        var probe = Path.Combine(outside, "Loose.cs");
        Directory.CreateDirectory(Path.Combine(outside, ".git"));
        await File.WriteAllTextAsync(Path.Combine(outside, TerseConfigFile.FileName), """{"policy":{"allowOverride":false,"rules":{"comments":{"action":"reject"}}}}""", TestContext.Current.CancellationToken);
        PolicyCache.Forget();

        try
        {
            var result = await FileService.WriteTextAsync(workspace.Workspace, probe, "public static class Loose\n{\n    public static int One()\n    {\n        // one\n        return 1;\n    }\n}\n", false, true, true, false, true, false, TestContext.Current.CancellationToken);

            Assert.False(result.IsOk);
            Assert.Equal(TerseErrorCode.PolicyViolation, result.Error!.Code);
            Assert.Contains("TERSE112", result.Error.Message, StringComparison.Ordinal);
            Assert.Contains("allowOverride=false", result.Error.Remedy, StringComparison.Ordinal);
            Assert.False(File.Exists(probe));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    private static PolicyFinding Finding(string measured, int line) =>
        new(PolicyRule.ParameterCount, PolicyAction.Warn, "src/Plumbing.cs", line, 5, "Plumbing.Write", measured, "5");

    private static async Task ConfigureAsync(TemporaryWorkspace workspace, string json)
    {
        PolicyCache.Forget();

        await File.WriteAllTextAsync(
            Path.Combine(workspace.Files.Root, TerseConfigFile.FileName),
            json,
            TestContext.Current.CancellationToken);
    }

    private static async Task<Result<string>> AddAsync(TemporaryWorkspace workspace, string declaration, bool allowPolicy)
    {
        var type = await ContainingTypeAsync(workspace);

        return await SymbolEditService.AddMemberAsync(
            workspace.Workspace,
            type,
            declaration,
            new EditOptions("add_member", DryRun: false, AllowErrors: false, AllowPolicy: allowPolicy),
            TestContext.Current.CancellationToken);
    }

    private static async Task<ISymbol> ContainingTypeAsync(TemporaryWorkspace workspace)
    {
        var project = workspace.Workspace.Solution.Projects.First(candidate => candidate.Name is "Fixture.Trading");
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        return compilation!.GetTypeByMetadataName("Fixture.Trading.OrderService")!;
    }

    [Fact]
    public async Task AnalyzeAsync_WithPolicyOn_ReportsTheViolationAsItsTerseRuleId()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"action":"reject"}}""");
        Assert.True((await AddAsync(workspace, "public int Go() => 1;", allowPolicy: true)).IsOk);

        var report = await AnalysisService.AnalyzeAsync(
            workspace.Workspace,
            workspace.Files.OrderServicePath,
            DiagnosticSeverity.Info,
            [],
            includeDeadCode: false,
            maxResults: 200,
            sinceLast: false,
            changed: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("TERSE105 warning Policy", report, StringComparison.Ordinal);
        Assert.Contains("OrderService.Go", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalyzeAsync_WithNoPolicyConfigured_ReportsNoPolicyFinding()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        PolicyCache.Forget();
        Assert.True((await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false)).IsOk);

        var report = await AnalysisService.AnalyzeAsync(
            workspace.Workspace,
            workspace.Files.OrderServicePath,
            DiagnosticSeverity.Info,
            [],
            includeDeadCode: false,
            maxResults: 200,
            sinceLast: false,
            changed: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain("TERSE1", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithAMalformedTerseJson_SaysSoOnTheEditInsteadOfSilentlyLeavingPolicyOff()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, "{\"policy\":");

        var result = await AddAsync(workspace, "public int Go() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.Contains("could not be read", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithAnUnknownRuleKey_NamesTheKeyOnTheEdit()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await ConfigureAsync(workspace, """{"policy":{"rules":{"methodLenght":10}}}""");

        var result = await AddAsync(workspace, "public int Balance() => 1;", allowPolicy: false);

        Assert.True(result.IsOk);
        Assert.Contains("methodLenght", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public void Introduced_ForAFileWhoseCodeHealthDeclined_ChargesIt()
    {
        PolicyFinding[] before = [Health(8.0)];
        PolicyFinding[] after = [Health(7.5)];

        Assert.Equal(7.5, Assert.Single(PolicyGate.Introduced(before, after)).Health);
    }

    [Fact]
    public void Introduced_ForAFileWhoseCodeHealthHeldOrImproved_ChargesNothing()
    {
        PolicyFinding[] before = [Health(8.0)];

        Assert.Empty(PolicyGate.Introduced(before, [Health(8.0)]));
        Assert.Empty(PolicyGate.Introduced(before, [Health(8.5)]));
    }

    [Fact]
    public void Introduced_ForAFileThatDroppedBelowTheThresholdForTheFirstTime_ChargesIt() =>
        Assert.Single(PolicyGate.Introduced([], [Health(8.9)]));

    [Fact]
    public void Introduced_ForAScoreThatDroppedWithNoNewSmell_ChargesNothingBecauseEverySmellWasAlreadyThere()
    {
        PolicyFinding[] before = [Smelly(8.8, "Low Cohesion GdiHost", "Complex Method GdiHost.OnSizeChanged")];
        PolicyFinding[] after = [Smelly(8.6, "Low Cohesion GdiHost", "Complex Method GdiHost.OnSizeChanged")];

        Assert.Empty(PolicyGate.Introduced(before, after));
    }

    [Fact]
    public void Introduced_ForAScoreThatDroppedWithANewSmell_ChargesItNamingOnlyTheNewSmell()
    {
        PolicyFinding[] before = [Smelly(8.9, "Low Cohesion GdiHost")];
        PolicyFinding[] after = [Smelly(8.8, "Low Cohesion GdiHost", "Complex Conditional GdiHost.OnSizeChanged")];

        var charged = Assert.Single(PolicyGate.Introduced(before, after));

        Assert.Equal("code health 8.8 - this edit introduced Complex Conditional GdiHost.OnSizeChanged; 1 smell(s) were already there", charged.Measured);
    }

    private static PolicyFinding Smelly(double score, params string[] smells) =>
        Health(score) with { Smells = [.. smells] };

    private static PolicyFinding Health(double score) =>
        new(PolicyRule.CodeHealth, PolicyAction.Warn, "src/Plumbing.cs", 1, 1, "<file>", string.Create(CultureInfo.InvariantCulture, $"code health {score}"), "9", "is below", score);

    [Fact]
    public void Introduced_ForTwoDocumentsOfOneFileWhoseDifferentScoresBothHold_ChargesNothing()
    {
        PolicyFinding[] before = [Health(8.0), Health(7.0)];
        PolicyFinding[] after = [Health(8.0), Health(7.0)];

        Assert.Empty(PolicyGate.Introduced(before, after));
    }

    [Fact]
    public void Introduced_ForTwoDocumentsOfOneFileWhoseLowestScoreDropped_ChargesItOnce() =>
        Assert.Equal(6.5, Assert.Single(PolicyGate.Introduced([Health(8.0), Health(7.0)], [Health(8.0), Health(6.5)])).Health);

    [Fact]
    public async Task WriteUnboundAsync_WithNoWorkspaceWhereThePolicyForbidsOverriding_RefusesTheRejectedComment()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-unbound-" + Guid.NewGuid().ToString("N"));
        var probe = Path.Combine(outside, "Loose.cs");
        Directory.CreateDirectory(Path.Combine(outside, ".git"));
        await File.WriteAllTextAsync(Path.Combine(outside, TerseConfigFile.FileName), """{"policy":{"allowOverride":false,"rules":{"comments":{"action":"reject"}}}}""", TestContext.Current.CancellationToken);
        PolicyCache.Forget();

        try
        {
            var result = await FileService.WriteUnboundAsync(probe, "public static class Loose\n{\n    public static int One()\n    {\n        // one\n        return 1;\n    }\n}\n", false, true, false, true, TestContext.Current.CancellationToken);

            Assert.Equal(TerseErrorCode.PolicyViolation, result.Error?.Code);
            Assert.False(File.Exists(probe));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task WriteTextAsync_IntoALinkedWorktreeWithNoTerseJson_AppliesTheMainCheckoutsPolicy()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var root = Path.Combine(Path.GetTempPath(), "terse-linked-" + Guid.NewGuid().ToString("N"));
        var probe = Path.Combine(root, "wt", "src", "Loose.cs");
        await LinkedWorktreeAsync(root, """{"policy":{"allowOverride":false,"rules":{"xmlDocs":{"action":"reject"}}}}""");

        try
        {
            var result = await FileService.WriteTextAsync(workspace.Workspace, probe, "public static class Loose\n{\n    /// <summary>One.</summary>\n    public static int One() => 1;\n}\n", false, true, false, false, false, false, TestContext.Current.CancellationToken);

            Assert.Equal(TerseErrorCode.PolicyViolation, result.Error?.Code);
            Assert.Contains("TERSE113", result.Error!.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(probe));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task LinkedWorktreeAsync(string root, string mainPolicy)
    {
        var own = Path.Combine(root, "main", ".git", "worktrees", "wt");
        Directory.CreateDirectory(own);
        Directory.CreateDirectory(Path.Combine(root, "wt", "src"));
        await File.WriteAllTextAsync(Path.Combine(own, "commondir"), "../..\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "wt", ".git"), "gitdir: " + own + "\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "main", TerseConfigFile.FileName), mainPolicy, TestContext.Current.CancellationToken);
        PolicyCache.Forget();
    }
}
