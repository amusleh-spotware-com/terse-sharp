using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyOverrideTests
{
    private const string TestFile = "tests/A.cs";

    private const string PolicyOpen = "\"policy\":{";

    private static PolicyFinding HealthFinding(PolicyAction action) =>
        new(PolicyRule.CodeHealth, action, TestFile, 1, 1, "<file>", "code health 7.5", "9", "is below");

    private const string Relaxing = """
        {"policy":{"rules":{"codeHealth":{"action":"reject","limit":9}},
          "overrides":[{"paths":["tests/"],"rules":{"codeHealth":{"action":"warn"}}}]}}
        """;

    [Fact]
    public void For_APathAnOverrideMatches_ChangesOnlyTheRulesTheOverrideNames()
    {
        var options = PolicySettings.Parse(Relaxing);
        var scoped = PolicyScope.For(options, "tests/Unit/LedgerTests.cs");

        Assert.Equal(new PolicyLimit(PolicyAction.Warn, 9), scoped.Options.Limit(PolicyRule.CodeHealth));
        Assert.Equal(options.Limit(PolicyRule.CognitiveComplexity), scoped.Options.Limit(PolicyRule.CognitiveComplexity));
        Assert.Equal(options.Limit(PolicyRule.MethodStatements), scoped.Options.Limit(PolicyRule.MethodStatements));
        Assert.Equal("tests/", scoped.Match?.Glob);
    }

    [Fact]
    public void For_APathNoOverrideMatches_KeepsTheRuleAsConfigured()
    {
        var scoped = PolicyScope.For(PolicySettings.Parse(Relaxing), "src/Ledger.cs");

        Assert.Equal(new PolicyLimit(PolicyAction.Reject, 9), scoped.Options.Limit(PolicyRule.CodeHealth));
        Assert.Null(scoped.Match);
    }

    [Fact]
    public void For_AnAbsolutePathOutsideTheWorkspace_IsNeverMatchedByARelativeGlob()
    {
        var outside = Path.Combine(Path.GetTempPath(), "tests", "LedgerTests.cs");

        Assert.Null(PolicyScope.For(PolicySettings.Parse(Relaxing), outside).Match);
    }

    [Fact]
    public void For_TwoMatchingOverrides_TakesTheMostSpecificWhicheverWasDeclaredFirst()
    {
        var options = PolicySettings.Parse("""
            {"policy":{"rules":{"codeHealth":{"action":"reject"}},"overrides":[
              {"paths":["tests/Unit/"],"rules":{"codeHealth":false}},
              {"paths":["tests/"],"rules":{"codeHealth":{"action":"warn"}}}]}}
            """);

        Assert.Equal(PolicyAction.Off, PolicyScope.For(options, "tests/Unit/A.cs").Options.Limit(PolicyRule.CodeHealth).Action);
        Assert.Equal("tests/Unit/", PolicyScope.For(options, "tests/Unit/A.cs").Match?.Glob);
        Assert.Equal(PolicyAction.Warn, PolicyScope.For(options, "tests/Other/A.cs").Options.Limit(PolicyRule.CodeHealth).Action);
    }

    [Theory]
    [InlineData("/*.Tests/**", "Ledger.Tests/LedgerTests.cs", true)]
    [InlineData("/*.Tests/**", "src/Ledger.Tests/LedgerTests.cs", false)]
    [InlineData("UnitTests", "UnitTests/Deep/LedgerTests.cs", true)]
    [InlineData("UnitTests", "src/UnitTests/LedgerTests.cs", false)]
    [InlineData("*Tests.cs", "src/Deep/LedgerTests.cs", true)]
    [InlineData("tests\\", "tests/LedgerTests.cs", true)]
    [InlineData("./tests/", "tests/LedgerTests.cs", true)]
    public void Match_ForEachPathSpelling_AnswersWhetherTheFileIsCovered(string glob, string path, bool expected)
    {
        var entry = new PolicyOverride([glob], [new PolicyRuleDelta(PolicyRule.CodeHealth, PolicyAction.Warn, null)]);

        Assert.Equal(expected, entry.Match(path) is not null);
    }

    [Fact]
    public void Parse_WithAnUnknownPolicyKey_NamesItAndListsTheKeysThatExist()
    {
        var options = PolicySettings.Parse("""{"policy":{"overides":[]}}""");

        Assert.Contains("overides", options.Ignored);
        Assert.Contains("policy keys are enabled, action, allowOverride", PolicySettings.Notice(options), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithAWellFormedOverride_DoesNotNameItAsIgnored()
    {
        var options = PolicySettings.Parse(Relaxing);

        Assert.Empty(options.Ignored);
        Assert.Null(PolicySettings.Notice(options));
        Assert.Single(options.Overrides);
    }

    [Fact]
    public void Parse_WithMalformedOverrideEntries_NamesEveryBadPartAndKeepsNone()
    {
        var options = PolicySettings.Parse("""
            {"policy":{"overrides":[{"paths":[],"rules":{"codeHealth":"loud"},"extra":1},5,{"paths":["tests/"]}]}}
            """);

        Assert.Equal(["overrides[0].extra", "overrides[0].rules.codeHealth", "overrides[0].paths", "overrides[1]", "overrides[2].rules"], options.Ignored);
        Assert.Empty(options.Overrides);
    }

    [Fact]
    public async Task LoadAsync_ForFilesBelowAHomeThatClosedTheEscapeHatch_IgnoresTheirOverridesEvenWhenOneReopensIt()
    {
        var directory = Directory.CreateTempSubdirectory("terse-override-chain-").FullName;
        var home = Path.Combine(directory, "home.json");
        var middle = Path.Combine(directory, "middle.json");
        var repository = Path.Combine(directory, "repo.json");

        try
        {
            await File.WriteAllTextAsync(home, """{"policy":{"allowOverride":false}}""", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(middle, Relaxing.Replace(PolicyOpen, "\"policy\":{\"allowOverride\":true,", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(repository, Relaxing, TestContext.Current.CancellationToken);

            var options = await PolicySettings.LoadAsync([home, middle, repository], home, TestContext.Current.CancellationToken);

            Assert.Empty(options.Overrides);
            Assert.Contains(middle + ": overrides (allowOverride=false in your home .terse.json)", options.Ignored);
            Assert.Contains(repository + ": overrides (allowOverride=false in your home .terse.json)", options.Ignored);
            Assert.Equal(PolicyAction.Reject, PolicyScope.For(options, TestFile).Options.Limit(PolicyRule.CodeHealth).Action);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_ForAHomeFileThatClosesTheEscapeHatchAndDeclaresOverrides_KeepsThemBelowIt()
    {
        var directory = Directory.CreateTempSubdirectory("terse-override-home-").FullName;
        var home = Path.Combine(directory, "home.json");
        var repository = Path.Combine(directory, "repo.json");

        try
        {
            await File.WriteAllTextAsync(home, Relaxing.Replace(PolicyOpen, "\"policy\":{\"allowOverride\":false,", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(repository, """{"policy":{"rules":{"methodStatements":12}}}""", TestContext.Current.CancellationToken);

            var options = await PolicySettings.LoadAsync([home, repository], home, TestContext.Current.CancellationToken);

            Assert.Single(options.Overrides);
            Assert.Equal(PolicyAction.Warn, PolicyScope.For(options, TestFile).Options.Limit(PolicyRule.CodeHealth).Action);
            Assert.Equal(12, PolicyScope.For(options, TestFile).Options.Limit(PolicyRule.MethodStatements).Value);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_ForAWorktreeCopyOfARepoFileThatClosesTheHatchItself_KeepsOneSetOfOverridesAndNamesNothing()
    {
        var directory = Directory.CreateTempSubdirectory("terse-override-worktree-").FullName;
        var main = Path.Combine(directory, "main.json");
        var worktree = Path.Combine(directory, "worktree.json");
        var content = Relaxing.Replace(PolicyOpen, "\"policy\":{\"allowOverride\":false,", StringComparison.Ordinal);

        try
        {
            await File.WriteAllTextAsync(main, content, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(worktree, content.Replace("\"tests/\"", "\"specs/\"", StringComparison.Ordinal), TestContext.Current.CancellationToken);

            var options = await PolicySettings.LoadAsync([main, worktree], null, TestContext.Current.CancellationToken);

            Assert.Empty(options.Ignored);
            Assert.Equal("specs/", Assert.Single(Assert.Single(options.Overrides).Paths));
            Assert.Null(PolicyScope.For(options, TestFile).Match);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Relaxed_ForAFindingTheOverrideRemoved_LabelsItAndTheVerdictPrintsANote()
    {
        var options = PolicySettings.Parse(Relaxing.Replace("{\"action\":\"warn\"}", "false", StringComparison.Ordinal));
        var unscoped = HealthFinding(PolicyAction.Reject);

        var relaxed = PolicyScope.Relaxed([unscoped], [], options);
        var lines = (PolicyVerdict.Clean with { Relaxed = relaxed }).Lines(dryRun: false);

        Assert.Equal("tests/", Assert.Single(relaxed).Override);
        Assert.Equal("NOTE policy override tests/ relaxed TERSE114  tests/A.cs:1  <file>  code health 7.5 is below 9 - rejected without it", Assert.Single(lines));
    }

    [Fact]
    public void Relaxed_ForAFindingTheScopedPassStillReports_IsNotNamed()
    {
        var options = PolicySettings.Parse(Relaxing);
        var finding = HealthFinding(PolicyAction.Reject);

        Assert.Empty(PolicyScope.Relaxed([finding], [finding with { Action = PolicyAction.Warn }], options));
    }

    [Fact]
    public void Parse_WithAnUnknownKeyInsideARuleObject_NamesItAndStillAppliesWhatItRecognises()
    {
        var options = PolicySettings.Parse("""
        {"policy":{"rules":{"codeHealth":{"acton":"warn","limit":8}},
          "overrides":[{"paths":["tests/"],"rules":{"codeHealth":{"action":"warn","limit":-1}}}]}}
        """);

        Assert.Equal(["codeHealth.acton", "overrides[0].rules.codeHealth.limit"], options.Ignored);
        Assert.Equal(8, options.Limit(PolicyRule.CodeHealth).Value);
        Assert.Equal(new PolicyLimit(PolicyAction.Warn, 8), PolicyScope.For(options, TestFile).Options.Limit(PolicyRule.CodeHealth));
    }

    [Fact]
    public void Relaxed_ForAWarningTheOverrideRemoved_SaysItWouldHaveWarned()
    {
        var options = PolicySettings.Parse(Relaxing.Replace("{\"action\":\"warn\"}", "false", StringComparison.Ordinal));
        var unscoped = HealthFinding(PolicyAction.Warn);

        var line = Assert.Single((PolicyVerdict.Clean with { Relaxed = PolicyScope.Relaxed([unscoped], [], options) }).Lines(dryRun: false));

        Assert.EndsWith(" - warned without it", line, StringComparison.Ordinal);
    }

    [Fact]
    public void MayEnforce_ForARuleOffEverywhereButAnOverride_IsTrueAndAnalyzeCountsItAsEnabled()
    {
        var options = PolicySettings.Parse("""
        {"policy":{"rules":{"codeHealth":false},"overrides":[{"paths":["src/"],"rules":{"codeHealth":{"action":"warn"}}}]}}
        """);

        Assert.True(PolicyScope.MayEnforce(options, PolicyRule.CodeHealth));
        Assert.False(PolicyScope.MayEnforce(options, PolicyRule.ChainedReferences));
        Assert.Contains("TERSE114", options.EnforcedIds());
        Assert.DoesNotContain(PolicyRules.Of(PolicyRule.ChainedReferences).Id, options.EnforcedIds());
    }
}
