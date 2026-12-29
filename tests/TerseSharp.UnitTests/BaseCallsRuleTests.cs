using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class BaseCallsRuleTests
{
    [Theory]
    [InlineData("OnDispose()")]
    [InlineData("On*")]
    [InlineData("")]
    public void Parse_ForAMethodNameItCannotRead_NamesTheSetting(string method) =>
        Assert.Equal(["baseCalls.methods"], PolicySettings.Parse("{\"policy\":{\"rules\":{\"baseCalls\":{\"methods\":[\"" + method + "\"]}}}}").Ignored);

    [Theory]
    [InlineData("baseCalls", "\"methods\":[\"OnDispose\"]", PolicyRule.BaseCalls)]
    [InlineData("memberOrder", "\"order\":[\"fields\",\"methods\"]", PolicyRule.MemberOrder)]
    public void Parse_ForAConventionWithoutAnAction_TurnsItOn(string rule, string setting, PolicyRule expected)
    {
        Assert.Equal(PolicyAction.Warn, PolicySettings.Parse("{\"policy\":{\"rules\":{\"" + rule + "\":{" + setting + "}}}}").Limit(expected).Action);
        Assert.Equal(PolicyAction.Off, PolicySettings.Parse("""{"policy":{}}""").Limit(expected).Action);
    }

    private const string Bases = "public abstract class Root { protected abstract void OnDispose(); } public class Middle : Root { protected override void OnDispose() { System.Console.WriteLine(); } public virtual void Exit() => System.Console.WriteLine(); public virtual void Enter() { } } ";

    [Theory]
    [InlineData("public sealed class Leaf : Middle { protected override void OnDispose() { } }", "overrides Middle.OnDispose and never calls it")]
    [InlineData("public sealed class Leaf : Middle { public override void Exit() => System.Console.Write(1); }", "overrides Middle.Exit and never calls it")]
    [InlineData("public sealed class Leaf : System.IO.MemoryStream { public override void Flush() { } }", "overrides MemoryStream.Flush and never calls it")]
    public void Findings_ForAnOverrideThatDropsItsBase_NameTheBaseMethod(string type, string measured) =>
        Assert.Equal([measured], Probe().Measured(Bases + type));

    [Theory]
    [InlineData("public sealed class Leaf : Middle { protected override void OnDispose() { base.OnDispose(); } public override void Exit() => base.Exit(); }")]
    [InlineData("public sealed class Leaf : Middle { public override string ToString() => string.Empty; }")]
    [InlineData("public sealed class Leaf : Root { protected override void OnDispose() { } }")]
    [InlineData("public sealed class Leaf : Middle { public override void Enter() { } }")]
    public void Findings_ForAnOverrideThatOwesNothing_AreNone(string type)
    {
        Assert.Empty(Probe().Errors(Bases + type));
        Assert.Empty(Probe().Measured(Bases + type));
    }

    private static CodeRuleProbe Probe() => new(PolicyRule.BaseCalls) { Policy = """{"policy":{"rules":{"baseCalls":{"methods":["OnDispose","Enter","Exit","Flush"]}}}}""" };
}
