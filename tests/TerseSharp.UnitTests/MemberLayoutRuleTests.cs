using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class MemberLayoutRuleTests
{
    private const string Fixture = """{"policy":{"rules":{"memberOrder":{"order":["constants | staticFields","fields","[SetUp]","Create*","methods | nestedTypes","tests","CollectedByGC"]}}}}""";

    [Theory]
    [InlineData("[Test] void Runs() { } int late;", "late stands below Runs", "move late up: fields come before tests")]
    [InlineData("[Test] void One() { } [Test] void Two() { } void Helper() { } [Test] void Three() { }", "Helper stands below Two", "move Helper up: methods or nestedTypes come before tests")]
    [InlineData("void Helper() { } object CreateService() => new(); object CreateOther() => new();", "Helper stands above members that come first", "move Helper down, behind the last of what comes before methods or nestedTypes")]
    [InlineData("[Test] void One() { } [Test] void CollectedByGC() { } [Test] void Two() { }", "Two stands below CollectedByGC", "move Two up: tests come before CollectedByGC")]
    [InlineData("int held; [Test] void One() { } [SetUp] void SetUp() { }", "SetUp stands below One", "move SetUp up: [SetUp] come before tests")]
    public void Findings_ForAMemberOutOfItsSlot_NameThatMemberAlone(string members, string measured, string fix)
    {
        var finding = Assert.Single(Ordered().Findings(Class(members)));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("const int Size = 1; static readonly int[] Steps = [1]; int held; [SetUp] void SetUp() { } object CreateService() => new(); void Helper() { } class Double { } [Test] void One() { } [Test] void CollectedByGC() { }")]
    [InlineData("int Size => 1; int held; Sample() { }")]
    [InlineData("int held; void Helper() { } [Test] void One() { }")]
    public void Findings_ForMembersInOrderOrWithoutASlot_AreNone(string members) =>
        Assert.Empty(Ordered().Measured(Class(members)));

    [Theory]
    [InlineData("gadgets")]
    [InlineData("")]
    [InlineData("fields | [")]
    [InlineData("fields,methods")]
    [InlineData("[SetUp],[TearDown]")]
    [InlineData("Create()")]
    public void Parse_ForASlotItCannotRead_NamesTheSetting(string slot) =>
        Assert.Equal(["memberOrder.order"], PolicySettings.Parse("{\"policy\":{\"rules\":{\"memberOrder\":{\"order\":[\"" + slot + "\"]}}}}").Ignored);

    [Fact]
    public void Introduced_ForAHelperAddedBesideAnOldOne_ChargesOnlyTheNewOne()
    {
        var before = Ordered().Findings(Class("[Test] void One() { } void Old() { }"));
        var after = Ordered().Findings(Class("[Test] void One() { } [Test] void Two() { } void Old() { } void New() { }"));

        Assert.Equal(["New stands below Two"], PolicyGate.Introduced(before, after).Select(static finding => finding.Measured));
    }

    [Theory]
    [InlineData("void M1() { } void M2() { } int f1; int f2;", 0)]
    [InlineData("void M1() { } void M2() { } int f1; int f2; int f3; void M3() { } int f4;", 1)]
    public void Introduced_WhenAnEditOnlyShiftsTheBlame_ChargesNoMoreThanItAdds(string members, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.MemberOrder) { Policy = """{"policy":{"rules":{"memberOrder":{"order":["fields","methods"]}}}}""" };
        var before = probe.Findings(Class("void M1() { } void M2() { } int f1; int f2; int f3;"));

        Assert.Equal(count, PolicyGate.Introduced(before, probe.Findings(Class(members))).Length);
    }

    [Theory]
    [InlineData("[SetUpAttribute]", "[SetUp]")]
    [InlineData("[SetUp]", "[NUnit.Framework.SetUp]")]
    [InlineData("[NUnit.Framework.SetUp]", "[SetUpAttribute]")]
    public void Findings_ForAnAttributeSlot_FollowEverySpellingOfTheAttribute(string slot, string written)
    {
        var probe = new CodeRuleProbe(PolicyRule.MemberOrder) { Policy = "{\"policy\":{\"rules\":{\"memberOrder\":{\"order\":[\"" + slot + "\",\"methods\"]}}}}" };

        Assert.Equal(["Prepare stands below Walk"], probe.Measured(Class("void Run() { } void Walk() { } " + written + " void Prepare() { }")));
    }

    [Theory]
    [InlineData("Mock<IFeed>", "memberSpacing.compact")]
    [InlineData("Mock", "")]
    public void Parse_ForACompactTypeItCannotRead_NamesTheSetting(string type, string ignored) =>
        Assert.Equal(ignored, string.Join(',', PolicySettings.Parse("{\"policy\":{\"rules\":{\"memberSpacing\":{\"compact\":[\"" + type + "\"]}}}}").Ignored));

    [Fact]
    public void Findings_ForATestWithoutASlotOfItsOwn_TreatItAsAMethod()
    {
        var probe = new CodeRuleProbe(PolicyRule.MemberOrder) { Policy = """{"policy":{"rules":{"memberOrder":{"order":["fields","methods"]}}}}""" };

        Assert.Equal(["held stands below One"], probe.Measured(Class("[Test] void One() { } int held;")));
    }

    [Theory]
    [InlineData("class Sample\n{\n    int one;\n    // about one\n\n    int two;\n}", 0)]
    [InlineData("class Sample\n{\n    int one;\n    /// <summary>Two.</summary>\n    int two;\n}", 1)]
    [InlineData("class Sample\n{\n    int one;\n    /** Two. */\n    int two;\n}", 1)]
    [InlineData("class Sample\n{\n    int one;\n    int two;\n}", 1)]
    [InlineData("class Sample\n{\n    Mock<int> one;\n    Mock<int> two;\n    void Run() { }\n}", 1)]
    [InlineData("class Sample\n{\n    Mock<int> one = new();\n    Mock<int> two;\n}", 1)]
    [InlineData("class Sample\n{\n    Mock<int> one;\n    Moq.Mock<int> two;\n\n    void Run() { }\n\n    [Test]\n    void Walk() { }\n}", 0)]
    [InlineData("class Sample\r\n{\r\n    int one;\r\n\r\n    int two;\r\n}", 0)]
    [InlineData("class Sample\n{\n    int one;\n#if DEBUG\n    int two;\n#endif\n}", 0)]
    [InlineData("enum Sample\n{\n    One,\n    Two,\n}", 0)]
    public void Findings_ForMembersOnAdjacentLines_AreOnePerMissingLine(string type, int count) =>
        Assert.Equal(Enumerable.Repeat("starts on the line after the member above it", count), new CodeRuleProbe(PolicyRule.MemberSpacing) { Policy = """{"policy":{"rules":{"memberSpacing":{"compact":["Mock"]}}}}""" }.Measured(type));

    private static CodeRuleProbe Ordered() => new(PolicyRule.MemberOrder) { Policy = Fixture };

    private static string Class(string members) => "class Sample { " + members + " }";
}
