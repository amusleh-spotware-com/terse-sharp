using System.Globalization;
using System.Text.RegularExpressions;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed partial class PolicyDocsTests
{
    [GeneratedRegex(@"```json\s+(.*?)```", RegexOptions.Singleline)]
    private static partial Regex Sample { get; }

    private const string Skill = "src/TerseSharp.Server/Assets/SKILL.md";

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

    private static bool IsNamed(PolicyRuleInfo rule, string readme) =>
        readme.Contains("`" + rule.Id + "`", StringComparison.Ordinal)
        && (rule.Group is PolicyGroup.Structure || readme.Contains("`" + rule.Key + "`", StringComparison.Ordinal));

    private static Task<string> TextOfAsync(string document) =>
        File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, document), TestContext.Current.CancellationToken);
}
