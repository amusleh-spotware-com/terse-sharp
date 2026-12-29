using TerseSharp.Core;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed class SealedReplayTests
{
    [Theory]
    [InlineData("public class Order { }", "Order", "public sealed class Order { }")]
    [InlineData("[System.Obsolete]\npublic partial record Order(int Id);", "Order", "[System.Obsolete]\npublic sealed partial record Order(int Id);")]
    [InlineData("class Line { }", "Order.Line", "sealed class Line { }")]
    [InlineData("static class Order { class Line { } }", "Order.Line", "static class Order { sealed class Line { } }")]
    public void From_WhenOnlyTheSealedRuleRefuses_AddsTheWord(string text, string declaration, string expected) =>
        Assert.Equal([expected], SealedReplay.From(Refused(Finding(PolicyRule.SealedByDefault, declaration)), [text])!);

    [Fact]
    public void From_ForSeveralFiles_SealsEachClassInItsOwnFile() => Assert.Equal(
        ["sealed class Order { } sealed class Line { }", "interface IStore { }", "sealed record Total;"],
        SealedReplay.From(
            Refused(Finding(PolicyRule.SealedByDefault, "Order"), Finding(PolicyRule.SealedByDefault, "Line"), Finding(PolicyRule.SealedByDefault, "Total")),
            ["class Order { } class Line { }", "interface IStore { }", "record Total;"])!);

    [Fact]
    public void From_WhenAnotherRuleRefusesToo_HoldsTheTextAsItWas() =>
        Assert.Null(SealedReplay.From(Refused(Finding(PolicyRule.SealedByDefault, "Order"), Finding(PolicyRule.Events, "Order")), ["class Order { }"]));

    [Theory]
    [InlineData("interface IStore { }")]
    [InlineData("class Order { } namespace Shop { class Order { } }")]
    public void From_WhenTheClassIsNotFoundOnce_HoldsTheTextAsItWas(string text) =>
        Assert.Null(SealedReplay.From(Refused(Finding(PolicyRule.SealedByDefault, "Order")), [text]));

    [Fact]
    public void Carried_ForAWriteOnlyTheSealedRuleRefuses_IssuesATokenThatHoldsItSealedAndSaysSo()
    {
        var answer = EditTools.Carried(
            Result.Fail<string>(Refused(Finding(PolicyRule.SealedByDefault, "Order"))),
            new EditTools.Carry("write_text", ["Order.cs"], ["class Order { }"]),
            "root");
        var token = answer[(answer.LastIndexOf('=') + 1)..];

        Assert.Contains("with sealed added to every class named above", answer, StringComparison.Ordinal);
        Assert.Equal(["sealed class Order { }"], RejectedEdits.Recall(token)!.Payloads);
    }

    private static TerseError Refused(params ReadOnlySpan<PolicyFinding> findings) =>
        Errors.PolicyViolation(new PolicyVerdict([.. findings], [], true, false));

    private static PolicyFinding Finding(PolicyRule rule, string declaration) =>
        new(rule, PolicyAction.Reject, "Order.cs", 1, 1, declaration, "open", "", "");
}
