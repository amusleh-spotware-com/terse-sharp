using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyBaselineTests
{
    [Theory]
    [InlineData(PolicyRule.TypeMethods, "215 methods", "215 methods", true)]
    [InlineData(PolicyRule.TypeMethods, "215 methods", "200 methods", true)]
    [InlineData(PolicyRule.TypeMethods, "215 methods", "216 methods", false)]
    [InlineData(PolicyRule.FieldsPerType, "16 fields", "17 fields", false)]
    [InlineData(PolicyRule.ConstructorDependencies, "6 constructor dependencies", "6 constructor dependencies", true)]
    [InlineData(PolicyRule.DuplicatedLiterals, "\"dry 9 run\" 8 times", "\"dry 9 run\" 7 times", true)]
    [InlineData(PolicyRule.DuplicatedLiterals, "\"dry 9 run\" 8 times", "\"dry 9 run\" 9 times", false)]
    [InlineData(PolicyRule.DuplicatedLiterals, "\"dryRun\" 8 times", "\"verbose\" 3 times", false)]
    [InlineData(PolicyRule.MeaninglessSuffix, "type name 'A' ends with 'B'", "type name 'A' ends with 'B'", true)]
    [InlineData(PolicyRule.MeaninglessSuffix, "type name 'A' ends with 'B'", "type name 'A' ends with 'C'", false)]
    public void Held_KeepsOnlyWhatIsNoWorseThanBefore(PolicyRule rule, string before, string after, bool held) =>
        Assert.Equal(held, PolicyBaseline.From([Finding(rule, before)]).Held(Finding(rule, after)));

    [Fact]
    public void Held_ForTwoPartsOfOneType_ComparesWithTheSmallerSoAGrownPartIsNeverHidden()
    {
        var baseline = PolicyBaseline.From([Finding(PolicyRule.TypeMethods, "12 methods"), Finding(PolicyRule.TypeMethods, "30 methods")]);

        Assert.True(baseline.Held(Finding(PolicyRule.TypeMethods, "12 methods")));
        Assert.False(baseline.Held(Finding(PolicyRule.TypeMethods, "13 methods")));
    }

    [Fact]
    public void Held_ForAnotherTypeOrNoBaseline_IsFalse()
    {
        var finding = Finding(PolicyRule.TypeMethods, "12 methods");

        Assert.False(PolicyBaseline.Empty.Held(finding));
        Assert.False(PolicyBaseline.From([finding]).Held(finding with { Declaration = "Shelf" }));
    }

    private static PolicyFinding Finding(PolicyRule rule, string measured) =>
        new(rule, PolicyAction.Warn, "src/Desk.cs", 3, 1, "Desk", measured, "10");
}
