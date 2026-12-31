namespace TerseSharp.UnitTests.Impact;

public sealed class JoinedEditTests
{
    [Fact]
    public async Task ANullablePropertyAndABodyBesideAnInitializerAnotherPartRuns_ReportWhatAFullCompileReports()
    {
        using var probe = new ImpactProbe()
            .Core("Api.cs", "public static class Api { public static string Name => \"\"; }")
            .Caller("Wide.A.cs", "public partial class Wide { public int Size { get; } = Api.Name.Length; public int Go() => 1; }")
            .Caller("Wide.B.cs", "public partial class Wide { public Wide() { } }")
            .Padded();

        var verdict = await probe.EditedTogetherAsync(
            ("Api.cs", "public static class Api { public static string? Name => \"\"; }"),
            ("Wide.A.cs", "public partial class Wide { public int Size { get; } = Api.Name.Length; public int Go() => 2; }"));

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.StartsWith("+1 CS8602 Wide.A.cs", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static class Echo { public static int Value => 2; }", null)]
    [InlineData("public static class Echo { public static int Value => absent; }", "CS0103")]
    public async Task ABodyAndTheMarkupAnotherProjectGeneratesFrom_ReportWhatAFullCompileReports(string markup, string? id)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public static class T { public static int Go() => 1; }")
            .Caller("C.cs", "public static class C { public static int M() => T.Go() + Echo.Value; }")
            .Markup("Page.razor", "public static class Echo { public static int Value => 1; }")
            .Generated(new EchoGenerator(), dependent: true)
            .Padded();

        var verdict = await probe.EditedTogetherAsync(("T.cs", "public static class T { public static int Go() => 2; }"), ("Page.razor", markup));

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Equal(id is null ? 0 : 1, verdict.Introduced.Count(found => id is not null && found.Contains(id, StringComparison.Ordinal)));
    }
}
