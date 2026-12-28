using TerseSharp.Server.Reports;

namespace TerseSharp.UnitTests.Reports;

public sealed class IssueDraftTests
{
    internal const string Good = "# find_usages misses a caller\n\n### Reproduction\nOne file, `Demo.cs`.\n\n### Actual\n0 usages\n\n### Expected\n1 usage\n";

    [Fact]
    public void Parse_OfAGoodDraft_KeepsTheTitleAndBodyAndHasNoProblem()
    {
        var draft = IssueDraft.Parse("\r\n" + Good.Replace("\n", "\r\n", StringComparison.Ordinal));

        Assert.Equal("find_usages misses a caller", draft.Title);
        Assert.StartsWith("### Reproduction", draft.Body, StringComparison.Ordinal);
        Assert.Equal("find_usages", draft.Tool);
        Assert.Empty(draft.Problems());
    }

    [Theory]
    [InlineData("C:\\Users\\ann\\app\\Pay.cs", "user folder")]
    [InlineData("c:/users/ann/app", "user folder")]
    [InlineData("/home/ann/app", "user folder")]
    [InlineData("/c/Users/ann", "user folder")]
    [InlineData("file:///home/ann/x", "user folder")]
    [InlineData("\\\\pc\\Users\\ann", "user folder")]
    [InlineData("/mnt/c/Users/ann", "user folder")]
    [InlineData("\"C:\\\\Users\\\\ann\\\\app\"", "user folder")]
    [InlineData("shown\u001b[8mhidden", "invisible character")]
    [InlineData("over\bwritten", "invisible character")]
    [InlineData("over\u202Ewritten", "invisible character")]
    [InlineData("zero\u200Bwidth", "invisible character")]
    [InlineData("tag\U000E0041", "invisible character")]
    [InlineData("\\\\wsl.localhost\\Ubuntu\\home\\ann\\app", "user folder")]
    [InlineData("\\\\wsl$\\Ubuntu\\home\\ann", "user folder")]
    [InlineData("/var/home/ann/app", "user folder")]
    [InlineData("/Volumes/Data/Users/ann", "user folder")]
    [InlineData("/c/users/ann", "user folder")]
    [InlineData("~/.claude/projects/-home-ann-SecretApp/x.jsonl", "user folder")]
    [InlineData("projects/C--Users-ann-SecretApp", "user folder")]
    [InlineData("{\"password\": \"Hunter2222\"}", "token")]
    [InlineData("\"apiKey\": \"f3a9c1d7e5b2\"", "token")]
    [InlineData("DB_PASSWORD=Hunter2222", "token")]
    [InlineData("CLIENT_SECRET=Hunter2222", "token")]
    [InlineData("ClientSecret=Hunter2222", "token")]
    [InlineData("DbPassword: Hunter2222", "token")]
    [InlineData("AccountKey=abcdefgh==", "token")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.abc", "token")]
    [InlineData("mail ann@corp.com", "email")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789", "token")]
    [InlineData("Password=Hunter2222;Server=x", "token")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----", "token")]
    public void Problems_ForPrivateText_NameItsKind(string text, string expected) =>
        Assert.Contains(expected, Assert.Single(IssueDraft.Parse(Good + text).Problems()), StringComparison.Ordinal);

    [Theory]
    [InlineData("C:\\wt\\fix-12\\Demo.slnx")]
    [InlineData("user@example.com")]
    [InlineData("the CancellationToken: default value")]
    [InlineData("src/Home/Users.cs")]
    [InlineData("MapGet(\"/api/users/{id}\")")]
    [InlineData("GET /users/7")]
    [InlineData("MapGet(\"/api/Users/{id}\")")]
    [InlineData("GET /api/Users/7")]
    [InlineData("C:\\demo\\Views\\Home\\Index.cshtml")]
    [InlineData("C:\\demo\\src\\Users\\UserService.cs")]
    [InlineData("C:/tmp/Demo/Pages/Users/List.razor")]
    [InlineData("/tmp/demo/src/Users/UserService.cs")]
    [InlineData("{\"path\":\"Demo\\\\Views\\\\Home\\\\Index.cshtml\"}")]
    [InlineData("https://example.com/home/page")]
    [InlineData("dotnet run --home-dir x")]
    [InlineData("cancellationToken: cancellationToken")]
    public void Problems_ForInventedPathsAndCode_AreNone(string text) => Assert.Empty(IssueDraft.Parse(Good + text).Problems());

    [Fact]
    public void Problems_ForAnEmptyDraft_NameEveryMissingPart() =>
        Assert.Equal(5, IssueDraft.Parse("no heading").Problems().Count);

    [Fact]
    public void Parse_OfALoneCarriageReturn_MakesItALineBreakSoItCannotHideTheTextBeforeIt() =>
        Assert.EndsWith("AcmePayroll\nharmless", IssueDraft.Parse(Good + "AcmePayroll\rharmless").Body, StringComparison.Ordinal);

    [Fact]
    public void Problems_ForAUserPath_QuoteItSoItCanBeFound() =>
        Assert.Equal(["it holds a path inside a user folder: C:\\Users\\ann"], IssueDraft.Parse(Good + "see C:\\Users\\ann\\app").Problems());

    [Theory]
    [InlineData("\\")]
    [InlineData("C:/")]
    [InlineData("(/")]
    [InlineData("a@")]
    [InlineData("terse ")]
    public void Problems_ForALongRepeatingText_AnswerQuickly(string unit)
    {
        var draft = IssueDraft.Parse(Good + string.Concat(Enumerable.Repeat(unit, 19_000 / unit.Length)));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();

        draft.Problems();

        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Problems_ForAnOversizedDraft_NameOnlyItsSize() =>
        Assert.Equal(["the text is over 20000 characters"], IssueDraft.Parse(Good + new string('a', 400_000)).Problems());

    [Fact]
    public void Named_ListsWholePrivateNamesOnly() =>
        Assert.Equal(["SecretApp"], IssueDraft.Parse(Good + "in SecretApp and Demography").Named(["SecretApp", "Demo.Core", "Demograph", "in", ""]));

    [Fact]
    public void Published_EndsWithTheProductAndAReferenceThatFollowsTheTitleAlone()
    {
        var draft = IssueDraft.Parse(Good);

        Assert.StartsWith(draft.Body, draft.Published, StringComparison.Ordinal);
        Assert.Contains(UsageReport.Product, draft.Published, StringComparison.Ordinal);
        Assert.EndsWith("Ref " + draft.Marker + "\n", draft.Published, StringComparison.Ordinal);
        Assert.Matches("^terse-report-[0-9a-f]{16}$", draft.Marker);
        Assert.Equal(draft.Marker, (draft with { Body = "other" }).Marker);
        Assert.NotEqual(draft.Marker, (draft with { Title = "other" }).Marker);
    }
}
