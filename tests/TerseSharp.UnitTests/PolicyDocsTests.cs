using System.Globalization;
using System.Text.RegularExpressions;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed partial class PolicyDocsTests
{
    [GeneratedRegex(@"```json\s+(.*?)```", RegexOptions.Singleline)]
    private static partial Regex Sample { get; }

    [GeneratedRegex(@"^\| `\w+`[^|]*\|[^|\r\n]+\| \d+ \|", RegexOptions.Multiline)]
    private static partial Regex TopicRow { get; }

    private const string Skill = "src/TerseSharp.Server/Assets/SKILL.md";

    private const string PolicySkill = "src/TerseSharp.Server/Assets/POLICY_SKILL.md";

    private const int PolicySkillBudget = 5000;

    [Fact]
    public async Task TheReadme_NamesEveryPolicyRuleByIdAndKey()
    {
        var readme = await TextOfAsync("README.md");
        var missing = PolicyRules.All.Where(rule => !IsNamed(rule, readme)).Select(static rule => rule.Id + " " + rule.Key).ToArray();

        Assert.True(PolicyRules.All.Count >= 72, "the rule list shrank to " + PolicyRules.All.Count.ToString(CultureInfo.InvariantCulture));
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("NUGET_README.md")]
    [InlineData(Skill)]
    public async Task TheDocs_NameEveryPolicyGroup(string document)
    {
        var text = await TextOfAsync(document);

        Assert.All(PolicyGroups.All, group => Assert.Contains("`" + group.Key + "`", text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("NUGET_README.md")]
    public async Task TheDocs_CountThePolicyRulesTheServerHas(string document) =>
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"{PolicyRules.All.Count} policy rules"), await TextOfAsync(document), StringComparison.Ordinal);

    [Theory]
    [InlineData("README.md")]
    [InlineData("NUGET_README.md")]
    public async Task TheDocs_CountTheRulesOfEveryTopic(string document)
    {
        var rows = TopicRow.Matches(await TextOfAsync(document)).Select(static match => match.Value).ToArray();

        Assert.All(PolicyGroups.All, group =>
        {
            var row = Assert.Single(rows, row => row.StartsWith("| `" + group.Key + "`", StringComparison.Ordinal));
            var expected = PolicyRules.All.Count(rule => rule.Group == group.Group);

            Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $"| {expected} |"), row, StringComparison.Ordinal);
            Assert.Equal(group.Default is PolicyAction.Off, row.Contains("*(off)*", StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task TheReadme_NamesTheDefaultOfEveryTopicRule()
    {
        var readme = await TextOfAsync("README.md");

        Assert.All(PolicyRules.All.Where(static rule => rule.Group is not PolicyGroup.Structure), rule => Assert.Matches(
            "`" + rule.Id + "` `" + rule.Key + @"` \| [^|]+ \| " + (rule.Action is PolicyAction.Off ? "off" : "on") + @" \|",
            readme));
    }

    [Fact]
    public async Task TheSkill_CountsTheTopicRulesAndEndsAtTheLastId()
    {
        var topics = PolicyRules.All.Count(static rule => rule.Group is not PolicyGroup.Structure);

        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"`{PolicyRules.All[^1].Id}`: {topics} rules in {PolicyGroups.All.Count} groups"), await TextOfAsync(Skill), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("NUGET_README.md")]
    [InlineData(Skill)]
    [InlineData(PolicySkill)]
    public async Task TheDocs_ShowOnlyPoliciesTheServerReadsWhole(string document)
    {
        var samples = Sample.Matches(await TextOfAsync(document)).Select(static match => match.Groups[1].Value).Where(static text => text.Contains("\"policy\"", StringComparison.Ordinal)).ToArray();

        Assert.NotEmpty(samples);
        Assert.All(samples, static sample =>
        {
            var options = PolicySettings.Parse(sample);

            Assert.Null(options.Failure);
            Assert.Empty(options.Ignored);
        });
    }

    [Fact]
    public async Task ThePolicySkill_NamesEverythingAConfigCanSay()
    {
        var text = await TextOfAsync(PolicySkill);
        string[] settings = [.. PolicyRules.All.Where(static rule => !rule.Settings.IsEmpty).SelectMany(static rule => rule.Settings.Prepend(rule.Key))];
        string[] names = [.. PolicyKeys.Order(), .. PolicyGroups.All.Select(static group => group.Key), .. settings, .. PolicyBanPresets.Names, .. PolicyBanSettings.Constructs, .. NamingDefaults.Keys().Split(", ")];

        var missing = names.Distinct(StringComparer.Ordinal).Where(name => !text.Contains("`" + name + "`", StringComparison.Ordinal)).ToArray();

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("BEFORE the first edit")]
    [InlineData("`bans.paths`")]
    [InlineData("`memberOrder`")]
    [InlineData("Never edit `.terse.json`")]
    public async Task TheSkill_TellsTheAgentToFollowThePolicyBeforeItIsRefused(string instruction) =>
        Assert.Contains(instruction, await TextOfAsync(Skill), StringComparison.Ordinal);

    [Fact]
    public async Task ThePolicySkill_StaysSmallAndTheMainSkillPointsToIt()
    {
        var used = SkillBudget.Used(await TextOfAsync(PolicySkill));

        Assert.True(used <= PolicySkillBudget, string.Create(CultureInfo.InvariantCulture, $"POLICY_SKILL.md costs {used} tokens, budget {PolicySkillBudget}"));
        Assert.Contains("`terse-policy`", await TextOfAsync(Skill), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePolicySkill_ProvesARuleWithTheDryRunThatSkipsTheCompile() =>
        Assert.Contains("`write_text dryRun=true allowErrors=true`", await TextOfAsync(PolicySkill), StringComparison.Ordinal);

    private static bool IsNamed(PolicyRuleInfo rule, string readme) =>
        readme.Contains("`" + rule.Id + "`", StringComparison.Ordinal)
        && (rule.Group is PolicyGroup.Structure || readme.Contains("`" + rule.Key + "`", StringComparison.Ordinal));

    private static Task<string> TextOfAsync(string document) =>
        File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, document), TestContext.Current.CancellationToken);
}
