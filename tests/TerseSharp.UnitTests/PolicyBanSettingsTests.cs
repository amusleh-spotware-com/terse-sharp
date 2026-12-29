using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyBanSettingsTests
{
    private const string FileOnly = """ "file":"BannedSymbols.txt" """;

    [Theory]
    [InlineData("""{"T:System.Random":"use RandomNumberGenerator."}""", "use RandomNumberGenerator", PolicyAction.Warn)]
    [InlineData("""{"T:System.Random":"reject"}""", null, PolicyAction.Reject)]
    [InlineData("""{"T:System.Random":true}""", null, PolicyAction.Warn)]
    [InlineData("""{"T:System.Random":{"message":"inject it","action":"reject"}}""", "inject it", PolicyAction.Reject)]
    [InlineData("""{"T:System.Random":{"message":"inject it"}}""", "inject it", PolicyAction.Warn)]
    public void Parse_WithAListedApi_ReadsItsMessageAndActionAndRunsTheRule(string apis, string? message, PolicyAction action)
    {
        var options = Parsed("\"apis\":" + apis);

        Assert.Empty(options.Ignored);
        Assert.Equal(new BannedApi("T:System.Random", message, action), Assert.Single(options.Bans.Apis));
        Assert.Equal(action, options.Limit(PolicyRule.BannedApis).Action);
        Assert.Contains(PolicyRule.BannedApis, options.Pinned);
    }

    [Theory]
    [InlineData("\"presets\":{\"syncOverAsync\":\"reject\",\"obsolete\":true}", PolicyRule.BannedApis, PolicyAction.Reject)]
    [InlineData("\"presets\":{\"obsolete\":true}", PolicyRule.BannedApis, PolicyAction.Warn)]
    [InlineData("\"presets\":{\"obsolete\":false}", PolicyRule.BannedApis, PolicyAction.Off)]
    [InlineData("\"constructs\":{\"region\":\"reject\"}", PolicyRule.BannedConstructs, PolicyAction.Reject)]
    public void Parse_WithASwitch_RaisesTheRuleToTheStrongestAction(string bans, PolicyRule rule, PolicyAction action)
    {
        var options = Parsed(bans);

        Assert.Empty(options.Ignored);
        Assert.Equal(action, options.Limit(rule).Action);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.Events).Action);
    }

    [Theory]
    [InlineData("\"presets\":{\"xyz\":true}", "bans.presets.xyz")]
    [InlineData("\"presets\":{\"obsolete\":\"loud\"}", "bans.presets.obsolete")]
    [InlineData("\"presets\":[\"xyz\"]", "bans.presets.xyz")]
    [InlineData("\"constructs\":[7]", "bans.constructs.7")]
    [InlineData("\"presets\":\"obsolete\"", "bans.presets")]
    [InlineData("\"apis\":[\"T:System.Random\"]", "bans.apis")]
    [InlineData("\"constructs\":{\"xyz\":true}", "bans.constructs.xyz")]
    [InlineData("\"apis\":{\"System.Random\":true}", "bans.apis.System.Random")]
    [InlineData("\"apis\":{\"T:System.Random\":7}", "bans.apis.T:System.Random")]
    [InlineData("\"apis\":{\"T:System.Random\":{\"why\":\"x\"}}", "bans.apis.T:System.Random")]
    [InlineData("\"apis\":{\"T:System.Random\":{\"message\":7}}", "bans.apis.T:System.Random")]
    [InlineData("\"file\":7", "bans.file")]
    [InlineData("\"types\":{}", "bans.types")]
    public void Parse_WithAnEntryItCannotRead_NamesIt(string bans, string ignored)
    {
        var options = Parsed(bans);

        Assert.Equal([ignored], options.Ignored);
        Assert.Equal(PolicyAction.Off, options.Limit(PolicyRule.BannedApis).Action);
    }

    [Fact]
    public void Parse_WithEveryConstruct_KnowsThemAll()
    {
        string[] names = ["region", "dynamic", "goto", "unsafe", "finalizer", "publicField", "staticMutableField", "publicSetter", "outParameter", "optionalParameter", "boolParameter", "tupleReturn", "multipleTypesPerFile", "memberHiding"];
        var options = Parsed("\"constructs\":{" + string.Join(",", names.Select(static name => "\"" + name + "\":true")) + "}");

        Assert.Empty(options.Ignored);
        Assert.Equal(names.Order(StringComparer.Ordinal), options.Bans.Constructs.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Parse_ForANearerFile_OverridesByKeyAndKeepsTheRest()
    {
        var far = Parsed(""" "apis":{"T:System.Random":"inject it","T:System.GC":"reject"},"presets":{"weakCrypto":"reject"} """);
        var near = PolicySettings.Parse("""{"policy":{"bans":{"apis":{"T:System.Random":{"action":"off"}},"presets":{"weakCrypto":"warn"}}}}""", far);

        Assert.Equal([new BannedApi("T:System.GC", null, PolicyAction.Reject), new BannedApi("T:System.Random", "inject it", PolicyAction.Off)], near.Bans.Apis.OrderBy(static entry => entry.Id, StringComparer.Ordinal));
        Assert.Equal(PolicyAction.Warn, near.Bans.Presets["weakCrypto"]);
    }

    [Fact]
    public void Parse_WithAListOfNames_TurnsEachOnAsTrueDoes()
    {
        var options = Parsed(""" "presets":["syncOverAsync"],"constructs":["region","goto"] """);

        Assert.Empty(options.Ignored);
        Assert.Equal(PolicyAction.Warn, options.Bans.Presets["syncOverAsync"]);
        Assert.Equal(["goto", "region"], options.Bans.Constructs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(PolicyAction.Warn, options.Limit(PolicyRule.BannedConstructs).Action);
        Assert.Empty(Parsed(""" "presets":[] """).Ignored);
    }

    [Theory]
    [InlineData("""{"rules":{"bannedApis":"off"},"bans":{"constructs":{"region":true}}}""", PolicyAction.Off)]
    [InlineData("""{"rules":{"bannedApis":"off"},"bans":{"apis":{"T:System.GC":"reject"}}}""", PolicyAction.Off)]
    [InlineData("""{"rules":{"bannedApis":"warn"},"bans":{"apis":{"T:System.GC":"reject"}}}""", PolicyAction.Warn)]
    [InlineData("""{"rules":{"bannedApis":true},"bans":{"apis":{"T:System.GC":"reject"}}}""", PolicyAction.Reject)]
    [InlineData("""{"bans":{"constructs":{"region":true}}}""", PolicyAction.Reject)]
    public void Parse_WhereTheNearerFileNamesTheRule_KeepsItsActionOverEveryBan(string near, PolicyAction expected)
    {
        var far = Parsed(""" "presets":{"ambientClock":"reject"} """);
        var options = PolicySettings.Parse("{\"policy\":" + near + "}", far);

        Assert.Equal(expected, options.Limit(PolicyRule.BannedApis).Action);
    }

    [Fact]
    public void Parse_WhereANearerFileBansWhatAFartherRuleTurnedOff_RunsTheBan()
    {
        var far = PolicySettings.Parse("""{"policy":{"rules":{"bannedApis":"off","bannedConstructs":"off"}}}""");
        var near = PolicySettings.Parse("""{"policy":{"bans":{"constructs":{"region":"reject"}}}}""", far);

        Assert.Equal(PolicyAction.Off, near.Limit(PolicyRule.BannedApis).Action);
        Assert.Equal(PolicyAction.Reject, near.Limit(PolicyRule.BannedConstructs).Action);
    }

    [Fact]
    public async Task LoadAsync_WithASymbolFileBesideARuleThatIsOff_LeavesTheRuleOff() =>
        Assert.Equal(PolicyAction.Off, (await LoadedAsync(FileOnly + "},\"rules\":{\"bannedApis\":\"off\"", "T:System.Random")).Limit(PolicyRule.BannedApis).Action);

    [Fact]
    public async Task LoadAsync_WithASymbolFilePastTheCeiling_NamesItUnread() =>
        Assert.EndsWith("bans.file BannedSymbols.txt (is past the 1 MB ceiling)", Assert.Single((await LoadedAsync(FileOnly, new string('/', 1024 * 1024 + 1))).Ignored), StringComparison.Ordinal);

    [Fact]
    public void Parse_WithOnlyTheGroup_TurnsOnEventsAndListsNothing()
    {
        var options = PolicySettings.Parse("""{"policy":{"groups":{"bans":true}}}""");

        Assert.Equal(PolicyAction.Warn, options.Limit(PolicyRule.Events).Action);
        Assert.Empty(options.Bans.Apis);
        Assert.Empty(options.Bans.Presets);
    }

    [Fact]
    public async Task LoadAsync_WithASymbolFile_JoinsItUnderTheEntriesOfTheSameConfig()
    {
        var options = await LoadedAsync(""" "file":"BannedSymbols.txt","apis":{"T:System.GC":"reject"} """, """
            // what we do not use
            T:System.Random; use RandomNumberGenerator // see the wiki
            T:System.GC;leave memory to the runtime, https://example.org/gc

            M:System.Environment.Exit(System.Int32)
            """);

        Assert.Empty(options.Ignored);
        Assert.Equal(
            [
                new BannedApi("M:System.Environment.Exit(System.Int32)", null, PolicyAction.Warn) { Origin = "bans.file" },
                new BannedApi("T:System.GC", "leave memory to the runtime, https://example.org/gc", PolicyAction.Reject),
                new BannedApi("T:System.Random", "use RandomNumberGenerator", PolicyAction.Warn) { Origin = "bans.file" },
            ],
            options.Bans.Apis.OrderBy(static entry => entry.Id, StringComparer.Ordinal));
        Assert.Equal(PolicyAction.Reject, options.Limit(PolicyRule.BannedApis).Action);
    }

    [Fact]
    public async Task LoadAsync_WithOnlyASymbolFile_RunsTheRule() =>
        Assert.Equal(PolicyAction.Warn, (await LoadedAsync(FileOnly, "T:System.Random")).Limit(PolicyRule.BannedApis).Action);

    [Theory]
    [InlineData(null, "bans.file BannedSymbols.txt (could not be read)")]
    [InlineData("System.Random;no kind\nT:System.GC", "bans.file BannedSymbols.txt (1 line(s) without a documentation id)")]
    public async Task LoadAsync_WithASymbolFileItCannotRead_NamesIt(string? symbols, string ignored) =>
        Assert.EndsWith(ignored, Assert.Single((await LoadedAsync(FileOnly, symbols)).Ignored), StringComparison.Ordinal);

    [Theory]
    [InlineData("syncOverAsync", "")]
    [InlineData("ambientClock", "")]
    [InlineData("cultureTraps", "")]
    [InlineData("legacyCollections", "")]
    [InlineData("legacyNetworking", "")]
    [InlineData("legacyThreading", "")]
    [InlineData("insecureSerialization", "T:System.Runtime.Serialization.Formatters.Soap.SoapFormatter,T:System.Runtime.Serialization.NetDataContractSerializer,T:System.Web.Script.Serialization.JavaScriptSerializer,T:System.Web.UI.LosFormatter,T:System.Web.UI.ObjectStateFormatter")]
    [InlineData("newtonsoftJson", "")]
    [InlineData("weakCrypto", "")]
    [InlineData("consoleOutput", "")]
    [InlineData("processControl", "M:System.Windows.Application.Shutdown(*),M:System.Windows.Forms.Application.Exit(*)")]
    [InlineData("serviceLocator", "M:Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetKeyedService(*),M:Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService(*),M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService(*),M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService(*),M:Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices(*),T:CommonServiceLocator.ServiceLocator,T:Microsoft.Practices.ServiceLocation.ServiceLocator")]
    [InlineData("legacyData", "T:System.Data.Linq.DataContext")]
    [InlineData("deadTypes", "T:System.Runtime.Remoting.RemotingConfiguration,T:System.Runtime.Remoting.RemotingServices")]
    public void Entries_ForAPreset_HoldIdsThatResolve(string preset, string elsewhere)
    {
        var entries = PolicyBanPresets.Entries(preset);
        var compilation = CSharpCompilation.Create("presets", references: new CodeRuleProbe(PolicyRule.BannedApis).References);

        Assert.NotEmpty(entries);
        Assert.All(entries, static entry => Assert.NotNull(entry.Message));
        Assert.Equal(elsewhere, string.Join(",", entries.Select(static entry => entry.Id).Where(id => id[0] is not 'N' && !BanIds.Resolves(id, compilation)).Order(StringComparer.Ordinal)));
    }

    private static PolicyOptions Parsed(string bans) => PolicySettings.Parse("{\"policy\":{\"bans\":{" + bans + "}}}");

    private static async Task<PolicyOptions> LoadedAsync(string bans, string? symbols)
    {
        var directory = Directory.CreateTempSubdirectory("terse-bans-");

        try
        {
            var config = Path.Combine(directory.FullName, ".terse.json");

            await File.WriteAllTextAsync(config, "{\"policy\":{\"bans\":{" + bans + "}}}", TestContext.Current.CancellationToken);

            if (symbols is not null)
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "BannedSymbols.txt"), symbols, TestContext.Current.CancellationToken);

            return await PolicySettings.LoadAsync([config], null, TestContext.Current.CancellationToken);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
