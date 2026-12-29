using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyGroupTests
{
    [Fact]
    public void All_NumbersEveryRuleByItsPlaceAndGivesEachTopicOneGroup()
    {
        Assert.Equal(PolicyRules.All.Select(static info => (int)info.Rule), Enumerable.Range(0, PolicyRules.All.Count));
        Assert.Equal(PolicyRules.All.Select(static info => info.Id), PolicyRules.All.Select(static info => "TERSE" + (100 + (int)info.Rule).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(PolicyRules.All.Count, PolicyRules.All.Select(static info => info.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(22, PolicyRules.All.Count(static info => info.Group is PolicyGroup.Structure));
        Assert.Equal(16, PolicyGroups.All.Count);
    }

    [Fact]
    public void Parse_WithAnEmptyPolicy_WarnsOnEveryTopicExceptTheQuietGroupsAndTheOptInRules()
    {
        var options = PolicySettings.Parse("""{"policy":{}}""");

        Assert.All(PolicyRules.All.Where(static info => info.Group is not PolicyGroup.Structure), info =>
            Assert.Equal(info.OptIn || info.Group is PolicyGroup.Bans or PolicyGroup.Functional or PolicyGroup.Conventions ? PolicyAction.Off : PolicyAction.Warn, options.Limit(info.Rule).Action));
    }

    [Fact]
    public void Parse_WithNoPolicySection_RunsNoTopicAndNoAnalyzer()
    {
        var options = PolicySettings.Parse("{}").Effective;

        Assert.All(PolicyRules.All.Where(static info => info.Group is not PolicyGroup.Structure), info => Assert.False(options.Enforces(info.Rule)));
        Assert.Empty(options.AnalyzerActions());
    }

    [Fact]
    public void Parse_WithAGroupAction_SetsItsRulesAndAnalyzersButNotAnOptInRule()
    {
        var options = PolicySettings.Parse("""{"policy":{"groups":{"async":"reject","functional":true}}}""");

        Assert.Equal(PolicyAction.Reject, options.Limit(PolicyRule.BlockingWait).Action);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.AcceptToken).Action);
        Assert.Equal(PolicyAction.Warn, options.Limit(PolicyRule.ImmutableData).Action);
        Assert.Equal(PolicyAction.Warn, options.Limit(PolicyRule.StringEquality).Action);
        Assert.Equal(PolicyAction.Reject, options.AnalyzerActions()["CA2016"]);
        Assert.Empty(options.Ignored);
    }

    [Fact]
    public void Parse_WithARuleEntry_BeatsItsGroupEvenWhenTheGroupIsSetInANearerFile()
    {
        var home = PolicySettings.Parse("""{"policy":{"rules":{"blockingWait":"off"}}}""");
        var near = PolicySettings.Parse("""{"policy":{"groups":{"async":"reject"}}}""", home);

        Assert.Equal(PolicyAction.Off, near.Limit(PolicyRule.BlockingWait).Action);
        Assert.Equal(PolicyAction.Reject, near.Limit(PolicyRule.AsyncShape).Action);
    }

    [Fact]
    public void Parse_WithATopLevelAction_LeavesBansAndFunctionalOff()
    {
        var options = PolicySettings.Parse("""{"policy":{"action":"reject"}}""");

        Assert.Equal(PolicyAction.Reject, options.Limit(PolicyRule.Comments).Action);
        Assert.Equal(PolicyAction.Reject, options.Limit(PolicyRule.StringEquality).Action);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.Events).Action);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.ImmutableData).Action);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.Inheritance).Action);
    }

    [Fact]
    public void Parse_WithAnalyzerIds_KeepsThemBesideTheGroupsAndNamesAnIdNoAnalyzerCanHave()
    {
        var options = PolicySettings.Parse("""{"policy":{"groups":{"async":"off"},"analyzers":{"CA1822":"reject","CA2200":"off","CS0168":"warn","CA18*":"warn"}}}""");
        var actions = options.AnalyzerActions();

        Assert.Equal(PolicyAction.Reject, actions["CA1822"]);
        Assert.False(actions.ContainsKey("CA2016"));
        Assert.False(actions.ContainsKey("CA2200"));
        Assert.Equal(["analyzers.CS0168", "analyzers.CA18*"], options.Ignored);
    }

    [Fact]
    public void Parse_WithARuleSetting_HoldsItAndNamesASettingTheRuleDoesNotHave()
    {
        var options = PolicySettings.Parse("""{"policy":{"rules":{"stringEquality":{"comparison":"OrdinalIgnoreCase"},"blockingWait":{"comparison":"Ordinal"}}}}""");

        Assert.Equal(["OrdinalIgnoreCase"], options.Settings["stringEquality.comparison"]);
        Assert.Equal(["blockingWait.comparison"], options.Ignored);
    }

    [Fact]
    public void Render_WritesTheGroupsAndNoTopicRule()
    {
        var rendered = PolicyDocument.Render();

        Assert.Contains("\"async\": \"warn\"", rendered, StringComparison.Ordinal);
        Assert.Contains("\"bans\": \"off\"", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("blockingWait", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForANameThePatternCannotJudgeInTime_SaysSoInsteadOfPassingIt()
    {
        var options = PolicySettings.Parse("""{"policy":{"action":"reject","naming":{"method":"^(([a-z])+.)+[A-Z]([a-z])+$"}}}""");
        var root = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText("class Sample { void " + new string('a', 40) + "() { } }", cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);

        var finding = Assert.Single(PolicyService.Inspect(root, "Sample.cs", options), static found => found.Rule is PolicyRule.Naming);

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.EndsWith("was not judged - the pattern ^(([a-z])+.)+[A-Z]([a-z])+$ passed its 1 s limit", finding.Render(), StringComparison.Ordinal);
    }
}
