using System.Text.Json.Nodes;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class PolicyBanScopeTests
{
    private const string Clock = "using System; using System.Globalization; class Sample { long Run() => Environment.TickCount64; }";

    [Theory]
    [InlineData("src/Shop/Order.cs", 1)]
    [InlineData("src/Shop/Clock/SystemClock.cs", 0)]
    [InlineData("tests/OrderTests.cs", 0)]
    public void Findings_ForAScopedApi_FollowThePathsOfItsEntry(string path, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedApis)
        {
            Path = path,
            Policy = """{"policy":{"bans":{"apis":{"P:System.Environment.TickCount64":{"message":"ask the clock","paths":["src/"],"except":["src/Shop/Clock/"]}}}}}""",
        };

        Assert.Equal(Enumerable.Repeat("uses Environment.TickCount64, which bans.apis forbids", count), probe.Measured(Clock));
    }

    [Theory]
    [InlineData("void Run() { CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; }", 1)]
    [InlineData("CultureInfo Run() => CultureInfo.CurrentCulture;", 0)]
    public void Findings_ForABannedSetter_AreTheAssignmentsAlone(string member, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedApis) { Policy = """{"policy":{"bans":{"apis":{"M:System.Globalization.CultureInfo.set_CurrentCulture(System.Globalization.CultureInfo)":"let the test framework set it"}}}}""" };
        var source = "using System.Globalization; class Sample { " + member + " }";

        Assert.Empty(probe.Errors(source));
        Assert.Equal(Enumerable.Repeat("sets CultureInfo.CurrentCulture, which bans.apis forbids", count), probe.Measured(source));
    }

    [Theory]
    [InlineData("void Run(Order order) { order.Status = 1; }", 1)]
    [InlineData("void Run(Order? order) { order?.Status = 1; }", 1)]
    [InlineData("void Run(Order order) { order.Status++; --order.Status; }", 2)]
    [InlineData("void Run(Order order) { (order.Status, _) = (1, 2); }", 1)]
    [InlineData("Order Run() => new() { Status = 1 };", 1)]
    [InlineData("int Run(Order order) => order.Status + (order.Status, 2).Item1;", 0)]
    public void Findings_ForABannedSetter_AreEveryWriteOutsideTheOwner(string member, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedApis) { Policy = """{"policy":{"bans":{"apis":{"M:Order.set_Status(*)":"let the order change its own status"}}}}""" };
        var source = "public sealed class Order { public int Status { get; set; } public void Close() => Status = 2; } class Sample { " + member + " }";

        Assert.Empty(probe.Errors(source));
        Assert.Equal(Enumerable.Repeat("sets Order.Status, which bans.apis forbids", count), probe.Measured(source));
    }

    [Theory]
    [InlineData("src/A/Sample.cs", "uses Clock.Read, which bans.apis forbids")]
    [InlineData("src/B/Sample.cs", "uses Clock, which bans.apis forbids")]
    public void Findings_OutsideTheScopeOfANarrowBan_StillFollowTheWiderOne(string path, string measured)
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedApis)
        {
            Path = path,
            Policy = """{"policy":{"bans":{"apis":{"M:Old.Clock.Read":{"paths":["src/A/"]},"T:Old.Clock":{"paths":["src/C/"]},"N:Old":{"paths":["src/B/"]}}}}}""",
        };

        Assert.Equal([measured], probe.Measured("namespace Old { public static class Clock { public static int Read() => 1; } } namespace New { class Sample { int Run() => Old.Clock.Read(); } }"));
    }

    [Theory]
    [InlineData("src/Sample.cs", 1)]
    [InlineData("tests/Sample.cs", 0)]
    public void Findings_ForAPresetApiWithAScopedEntryThatIsOff_StayOnElsewhere(string path, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedApis) { Path = path, Policy = """{"policy":{"bans":{"presets":{"ambientClock":"warn"},"apis":{"P:System.DateTime.UtcNow":{"action":"off","paths":["tests/"]}}}}}""" };

        Assert.Equal(count, probe.Measured("class Sample { System.DateTime Run() => System.DateTime.UtcNow; }").Length);
    }

    [Theory]
    [InlineData("src/Sample.cs", "use the seeded one")]
    [InlineData("tests/Sample.cs", "pass a seed")]
    public void Findings_ForANearerEntryWithPaths_LeaveTheWiderOneInForceElsewhere(string path, string fix)
    {
        var home = PolicySettings.Parse("""{"policy":{"bans":{"apis":{"T:System.Random":"pass a seed"},"text":{"\\bRandom\\b":"pass a seed"}}}}""");
        var near = PolicySettings.Parse("""{"policy":{"bans":{"apis":{"T:System.Random":{"message":"use the seeded one","paths":["src/"]}},"text":{"\\bRandom\\b":{"message":"use the seeded one","paths":["src/"]}}}}}""");
        var options = home with { Bans = home.Bans with { Apis = PolicyBanList.Merged([.. home.Bans.Apis, .. near.Bans.Apis]), Texts = PolicyBanList.Merged([.. home.Bans.Texts, .. near.Bans.Texts]) } };
        var text = BannedTextRule.Findings("new Random()", new RuleContext(options, null) { Path = path }, null);

        Assert.Equal([fix], text.Select(static finding => finding.Fix));
        Assert.Equal(fix, BanIndex.For(new RuleContext(options, null)).Find("T:System.Random", path)?.Message);
    }

    [Fact]
    public void Merged_ForANearerEntryWithoutPaths_ReplacesEveryFartherOneAndKeepsTheMessage()
    {
        var home = PolicySettings.Parse("""{"policy":{"bans":{"apis":{"T:System.Random":{"message":"pass a seed","paths":["src/"]}}}}}""");
        var entry = Assert.Single(PolicyBanList.Merged([.. home.Bans.Apis, new BannedApi("T:System.Random", null, PolicyAction.Reject)]));

        Assert.Equal(("pass a seed", PolicyAction.Reject, true), (entry.Message, entry.Action, entry.Scope.Covers("tests/A.cs")));
    }

    [Theory]
    [InlineData("apis", "{\"T:System.Random\":{\"paths\":\"src/\"}}", "bans.apis.T:System.Random")]
    [InlineData("apis", "{\"T:System.Random\":{\"paths\":[]}}", "bans.apis.T:System.Random")]
    [InlineData("text", "{\"(\":true}", "bans.text.(")]
    [InlineData("text", "{\".*\":true}", "bans.text..*")]
    [InlineData("paths", "{\" \":true}", "bans.paths. ")]
    [InlineData("paths", "[\"src/\"]", "bans.paths")]
    public void Parse_ForAnEntryItCannotRead_NamesIt(string section, string entries, string ignored) =>
        Assert.Equal([ignored], PolicySettings.Parse("{\"policy\":{\"bans\":{\"" + section + "\":" + entries + "}}}").Ignored);

    [Fact]
    public void Findings_ForBannedText_NameTheLineTheTextStartsOn()
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedText) { Policy = Text("^\\s*#\\s*if\\b.*\\bMAC\\b", "put it behind an interface") };
        var finding = Assert.Single(probe.Findings("class Sample\n{\n    void Run()\n    {\n#if MAC\n        Run();\n#endif\n    }\n}\n"));

        Assert.Equal(("writes #if MAC, which bans.text forbids", "put it behind an interface", 5, PolicyAction.Reject), (finding.Measured, finding.Fix, finding.Line, finding.Action));
    }

    [Fact]
    public void Findings_ForBannedTextBelowABlankLine_NameTheLineOfTheText()
    {
        var probe = new CodeRuleProbe(PolicyRule.BannedText) { Policy = Text("^\\s*#\\s*if\\b.*\\bMAC\\b", "put it behind an interface") };

        Assert.Equal(4, Assert.Single(probe.Findings("class Sample\r\n{\r\n\r\n#if MAC\r\n#endif\r\n}\r\n")).Line);
    }

    [Theory]
    [InlineData("class Sample; // TODO\r\nclass Other;\r\n")]
    [InlineData("class Sample; // TODO\nclass Other;\n")]
    public void Findings_ForBannedTextAtTheEndOfALine_FollowBothLineEndings(string source) =>
        Assert.Single(new CodeRuleProbe(PolicyRule.BannedText) { Policy = Text("TODO$", "finish it") }.Findings(source));

    [Theory]
    [InlineData("build/App.csproj", "<Project>\n  <LangVersion>14</LangVersion>\n</Project>", 1)]
    [InlineData("notes/App.md", "<LangVersion>14</LangVersion>", 0)]
    public async Task EvaluateAsync_ForAFileThatIsNoCSharp_JudgesItsText(string path, string text, int count)
    {
        using var sandbox = new PolicySandbox("""{"policy":{"bans":{"text":{"<LangVersion>":{"message":"the root props file sets it","action":"reject","paths":["**/*.csproj"]}}}}}""");

        Directory.CreateDirectory(sandbox.PathOf(Path.GetDirectoryName(path)!));

        var verdict = await TextPolicyGate.EvaluateAsync(null, [new PolicySource(sandbox.PathOf(path), "", text)], false, TestContext.Current.CancellationToken);

        Assert.Equal(Enumerable.Repeat("writes <LangVersion>, which bans.text forbids", count), verdict.Rejected.Select(static finding => finding.Measured));
    }

    [Theory]
    [InlineData("Directory.Build.props", PolicyAction.Warn)]
    [InlineData("src/Icons.g.cs", PolicyAction.Reject)]
    [InlineData("src/Handmade.g.cs", null)]
    [InlineData("src/Order.cs", null)]
    public void Findings_ForAProtectedPath_TakeTheActionOfTheClosestEntry(string path, PolicyAction? expected)
    {
        var options = PolicySettings.Parse("""{"policy":{"bans":{"paths":{"**/*.g.cs":{"message":"run the generator","action":"reject"},"src/Handmade.g.cs":"off","Directory.Build.props":true}}}}""");

        Assert.Empty(options.Ignored);
        Assert.Equal(expected, ProtectedPaths.Findings([path], options) is [var finding] ? finding.Action : null);
    }

    [Theory]
    [InlineData("{\"policy\":{\"action\":\"warn\"}}", true)]
    [InlineData("{\"policy\":{\"enabled\":false}}", false)]
    [InlineData("{\"tools\":{}}", false)]
    public async Task DescribeAsync_ForAWorkspace_NamesItsPolicyFileOnlyWhereAPolicyRuns(string config, bool named)
    {
        using var sandbox = new PolicySandbox(config);
        var line = await PolicyFiles.DescribeAsync(sandbox.Root, home: null, TestContext.Current.CancellationToken);

        Assert.Equal(named, line?.StartsWith("policy=.terse.json - ", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public async Task DescribeAsync_ForAPolicyFileThatIsNoJson_WarnsInsteadOfNamingIt()
    {
        using var sandbox = new PolicySandbox("{ \"policy\": ");

        Assert.StartsWith("WARNING terse: " + sandbox.PathOf(".terse.json") + " policy could not be read - ", await PolicyFiles.DescribeAsync(sandbox.Root, home: null, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Directory.Build.props", "Directory.Build.props", "src/Directory.Build.props")]
    [InlineData("docs/*.md", "docs/a.md", "docs/sub/a.md")]
    [InlineData("src/", "src/sub/A.cs", "lib/src/A.cs")]
    [InlineData("{Core,Common}/**", "Common/A.cs", "Other/A.cs")]
    [InlineData("*.md", "docs/sub/a.md", "a.txt")]
    [InlineData("**/*.g.cs", "src/sub/A.g.cs", "src/A.cs")]
    public void Covers_ForEveryPathFormTheSkillTeaches_MatchesWhatItSays(string path, string inside, string outside)
    {
        var scope = new BanScope([path], []);

        Assert.True(scope.Covers(inside));
        Assert.False(scope.Covers(outside));
    }

    [Fact]
    public async Task RefusalAsync_ForAToolWithoutAnOverride_NamesTheEntryAndItsMessage()
    {
        using var sandbox = new PolicySandbox("""{"policy":{"bans":{"paths":{"Directory.Packages.props":{"message":"ask before a version moves","action":"reject"},"*.sln":true}}}}""");

        var refused = await WriteRefusal.ForFilesAsync(sandbox.Root, [sandbox.PathOf("Directory.Packages.props")], TestContext.Current.CancellationToken);

        Assert.Equal(TerseErrorCode.PolicyViolation, refused?.Code);
        Assert.StartsWith("ask before a version moves", refused?.Remedy, StringComparison.Ordinal);
        Assert.Null(await WriteRefusal.ForFilesAsync(sandbox.Root, [sandbox.PathOf("App.sln"), sandbox.PathOf("App.cs")], TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Known", "Directory.Packages.props", false)]
    [InlineData("Fresh", "Directory.Packages.props", true)]
    [InlineData("Fresh", "App.csproj", true)]
    public async Task AddPackage_WithCentralVersions_IsRefusedOnlyWhereAProtectedFileWouldChange(string package, string guarded, bool refused)
    {
        const string Versions = "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageVersion Include=\"Known\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n";
        using var sandbox = new PolicySandbox("{\"policy\":{\"bans\":{\"paths\":{\"" + guarded + "\":\"reject\"}}}}");

        await File.WriteAllTextAsync(sandbox.PathOf("Directory.Packages.props"), Versions, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sandbox.PathOf("App.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n", TestContext.Current.CancellationToken);

        var added = await ProjectFile.AddPackage(sandbox.Root, sandbox.PathOf("App.csproj"), package, "1.0.0", dryRun: false);

        Assert.Equal(refused, added.Error?.Code is TerseErrorCode.PolicyViolation);
        Assert.Equal(Versions, await File.ReadAllTextAsync(sandbox.PathOf("Directory.Packages.props"), TestContext.Current.CancellationToken));
        Assert.Equal(!refused, (await File.ReadAllTextAsync(sandbox.PathOf("App.csproj"), TestContext.Current.CancellationToken)).Contains(package, StringComparison.Ordinal));
    }

    private static string Text(string pattern, string message) => new JsonObject
    {
        ["policy"] = new JsonObject
        {
            ["bans"] = new JsonObject { ["text"] = new JsonObject { [pattern] = new JsonObject { ["message"] = message, ["action"] = "reject" } } },
        },
    }.ToJsonString();

    private sealed class PolicySandbox : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-ban-scope-");

        public PolicySandbox(string policy)
        {
            Directory.CreateDirectory(PathOf(".git"));
            File.WriteAllText(PathOf(".terse.json"), policy);
        }

        public string Root => directory.FullName;

        public string PathOf(string relative) => Path.Combine(directory.FullName, relative);

        public void Dispose() => directory.Delete(recursive: true);
    }
}
