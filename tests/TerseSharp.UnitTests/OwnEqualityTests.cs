using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OwnEqualityTests
{
    private const string Engine = """
        public class Engine
        {
            public static bool operator ==(Engine? left, Engine? right) => ReferenceEquals(left, right);
            public static bool operator !=(Engine? left, Engine? right) => !(left == right);
            public override bool Equals(object? other) => ReferenceEquals(this, other);
            public override int GetHashCode() => 1;
            public void Stop() { }
        }
        public class Body : Engine { }
        public class Plain { public void Stop() { } }
        """;

    [Theory]
    [InlineData(PolicyRule.SuspiciousCode, "bool Run(System.Collections.Generic.Dictionary<int, T> pool) => pool[1] == null;")]
    [InlineData(PolicyRule.SuspiciousCode, "void Run(T body) { body.Stop(); if (body == null) return; body.Stop(); }")]
    [InlineData(PolicyRule.ModernApi, "void Run(T body) { if (body == null) throw new System.ArgumentNullException(nameof(body)); body.Stop(); }")]
    public void Findings_ForANullTestOnATypeWhoseBaseDefinesEquality_AreEmptyWhereAPlainTypeIsReported(PolicyRule rule, string member)
    {
        var probe = new CodeRuleProbe(rule) { Others = [Engine] };

        Assert.Empty(probe.Errors(Sample(member, "Body")));
        Assert.Empty(probe.Measured(Sample(member, "Body")));
        Assert.Single(probe.Measured(Sample(member, "Plain")));
    }

    [Fact]
    public void Fix_ForAForgivenValueWhoseBaseDefinesEquality_NeverOffersAPattern() =>
        Assert.Equal(
            "test body == null first - its type defines ==, and a pattern would skip that",
            Assert.Single(new CodeRuleProbe(PolicyRule.NullForgiving) { Others = [Engine] }.Findings(Sample("void Run(T? body) { body!.Stop(); }", "Body"))).Fix);

    private static string Sample(string member, string type) => "public sealed class Sample { " + member.Replace("T>", type + ">", StringComparison.Ordinal).Replace("(T ", "(" + type + " ", StringComparison.Ordinal).Replace("(T? ", "(" + type + "? ", StringComparison.Ordinal) + " }";
}
