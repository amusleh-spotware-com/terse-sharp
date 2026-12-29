using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class BannedApisRuleTests
{
    private const string RandomOnly = """ "apis":{"T:System.Random":"use RandomNumberGenerator"} """;

    [Theory]
    [InlineData("Random? held;", 1)]
    [InlineData("void Run(Random source) { }", 1)]
    [InlineData("Random? Run() => null;", 1)]
    [InlineData("void Run() { Random? local = null; _ = local; }", 1)]
    [InlineData("List<Random> held = [];", 1)]
    [InlineData("object Run() => typeof(Random);", 1)]
    [InlineData("bool Run(object value) => value is Random;", 1)]
    [InlineData("object Run() => new Random();", 1)]
    [InlineData("void Run() { Take(new()); } void Take(System.Random source) { }", 2)]
    [InlineData("int Run() => Random.Shared.Next();", 1)]
    [InlineData("Random held = new();", 1)]
    public void Findings_ForABannedType_MatchEveryPosition(string member, int count)
    {
        var probe = Listing(RandomOnly);

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Equal(Enumerable.Repeat(("uses Random, which bans.apis forbids", "use RandomNumberGenerator"), count), probe.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    [Theory]
    [InlineData("\"M:System.Console.WriteLine(System.String)\":true", "void Run() { Console.WriteLine(\"a\"); Console.WriteLine(1); }", "uses Console.WriteLine, which bans.apis forbids", "write it without Console.WriteLine")]
    [InlineData("\"M:System.Console.WriteLine(*)\":\"log it\"", "void Run() => Console.WriteLine(1);", "uses Console.WriteLine, which bans.apis forbids", "log it")]
    [InlineData("\"P:System.Threading.Tasks.Task`1.Result\":true", "int Run(Task<int> work) => work.Result;", "uses Task.Result, which bans.apis forbids", "write it without Task.Result")]
    [InlineData("\"M:System.Linq.Enumerable.ToList(*)\":true", "object Run(int[] values) => values.ToList();", "uses Enumerable.ToList, which bans.apis forbids", "write it without Enumerable.ToList")]
    [InlineData("\"M:System.Threading.Thread.#ctor(*)\":\"Task.Run\"", "object Run(Thread other) => new Thread(() => { });", "uses new Thread, which bans.apis forbids", "Task.Run")]
    [InlineData("\"T:System.Single\":true", "void Run(float value) { }", "uses Single, which bans.apis forbids", "write it without Single")]
    [InlineData("\"T:System.SerializableAttribute\":true", "[Serializable] sealed class Data { }", "uses SerializableAttribute, which bans.apis forbids", "write it without SerializableAttribute")]
    [InlineData("\"P:System.String.Chars(System.Int32)\":true", "char Run(string text) => text[0];", "uses String.this[], which bans.apis forbids", "write it without String.this[]")]
    [InlineData("\"E:System.AppDomain.ProcessExit\":true", "void Run(EventHandler stop) => AppDomain.CurrentDomain.ProcessExit += stop;", "uses AppDomain.ProcessExit, which bans.apis forbids", "write it without AppDomain.ProcessExit")]
    [InlineData("\"N:System.Text\":true", "object Run() => new System.Text.RegularExpressions.Regex(\"a\");", "uses Regex, which bans.apis forbids", "write it without Regex")]
    public void Findings_ForABannedId_NamesTheUse(string apis, string member, string measured, string fix)
    {
        var probe = Listing("\"apis\":{" + apis + "}");

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Equal([(measured, fix)], probe.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    [Theory]
    [InlineData(RandomOnly, "string Run() => nameof(Random);")]
    [InlineData(RandomOnly, "int Random() => 4; int Run() => Random();")]
    [InlineData(RandomOnly, "void Run() { var source = Make(); } Mine.Random Make() => new Mine.Random();")]
    [InlineData("\"apis\":{\"T:System.Collections.Queue\":true}", "Queue<int> held = new Queue<int>();")]
    [InlineData("\"apis\":{\"T:Mine.Legacy\":true,\"M:Mine.Legacy.Raw(*)\":true}", "")]
    [InlineData("\"apis\":{\"N:Mine\":true}", "")]
    [InlineData("\"presets\":{\"weakCrypto\":true},\"apis\":{\"T:System.Security.Cryptography.MD5\":\"off\"}", "byte[] Run(byte[] data) => System.Security.Cryptography.MD5.HashData(data);")]
    public void Findings_ForAnInnocentLookAlike_IsSilent(string bans, string member)
    {
        var probe = Listing(bans);
        var source = Class(member) + " namespace Mine { class Random { } class Legacy { Legacy? next; int Raw() => 1; int Run() => Raw() + (next is null ? 0 : 1); } }";

        Assert.Empty(probe.Errors(source));
        Assert.Empty(probe.Measured(source));
    }

    [Theory]
    [InlineData("syncOverAsync", "int Run(Task<int> work) => work.GetAwaiter().GetResult();", "uses TaskAwaiter.GetResult, which bans.presets.syncOverAsync forbids", "await the task")]
    [InlineData("ambientClock", "DateTime Run() => DateTime.UtcNow;", "uses DateTime.UtcNow, which bans.presets.ambientClock forbids", "ask an injected TimeProvider or clock for the time")]
    [InlineData("cultureTraps", "string Run(string text) => text.ToUpper() + text.ToUpperInvariant();", "uses String.ToUpper, which bans.presets.cultureTraps forbids", "ToUpperInvariant, or pass the culture")]
    [InlineData("legacyCollections", "object Run() => new System.Collections.ArrayList();", "uses ArrayList, which bans.presets.legacyCollections forbids", "List<T>")]
    [InlineData("processControl", "void Run() => Environment.Exit(1);", "uses Environment.Exit, which bans.presets.processControl forbids", "return an exit code from Main, or stop the host")]
    [InlineData("serviceLocator", "object? Run(IServiceProvider services) => services.GetService(typeof(int));", "uses IServiceProvider.GetService, which bans.presets.serviceLocator forbids", "take the service as a constructor parameter")]
    [InlineData("obsolete", "[Obsolete(\"Use New instead.\")] void Old() { } void Run() => Old();", "uses Sample.Old, which is marked [Obsolete]", "Use New instead")]
    [InlineData("obsolete", "[Obsolete] sealed class Old { } object Run() => new Old();", "uses Old, which is marked [Obsolete]", "use the replacement its documentation names")]
    [InlineData("obsolete", "[Obsolete(\"gone\", DiagnosticId = \"X1\")] int Old => 1; int Run() => Old;", "uses Sample.Old, which is marked [Obsolete] (X1)", "gone")]
    public void Findings_ForAPreset_NamesTheUseAndTheReplacement(string preset, string member, string measured, string fix)
    {
        var probe = Listing("\"presets\":{\"" + preset + "\":\"reject\"}");

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Equal([(measured, fix, PolicyAction.Reject)], probe.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "", finding.Action)));
    }

    [Theory]
    [InlineData("[Obsolete] void Old() { } [Obsolete] void Run() => Old();")]
    [InlineData("int Run(Span<int> values, ReadOnlySpan<char> text) => values.Length + text.Length;")]
    [InlineData("void Run() { var made = Make(); } string Make() => string.Empty;")]
    public void Findings_ForTheObsoletePreset_LeavesObsoleteCodeAndRefStructsAlone(string member)
    {
        var probe = Listing(""" "presets":{"obsolete":true} """);

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Empty(probe.Measured(Class(member)));
    }

    [Fact]
    public void Findings_ForANestedNamespaceOfAPreset_FindTypesAndExtensions()
    {
        var probe = Listing(""" "presets":{"newtonsoftJson":true} """) with
        {
            Others = ["namespace Newtonsoft.Json { public static class JsonConvert { public static string SerializeObject(object value) => string.Empty; } } namespace Newtonsoft.Json.Linq { public static class Extensions { public static int Values(this string text) => 1; } }"],
        };
        const string Source = "using Newtonsoft.Json; using Newtonsoft.Json.Linq; class Sample { int Run() => JsonConvert.SerializeObject(this).Values(); }";

        Assert.Empty(probe.Errors(Source));
        Assert.Equal(["uses Extensions.Values, which bans.presets.newtonsoftJson forbids", "uses JsonConvert, which bans.presets.newtonsoftJson forbids"], probe.Measured(Source).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("void Run(IQueryable<string> names, string name) { names.Where(item => item.ToLower().StartsWith(name)); }", 0)]
    [InlineData("void Run(IQueryable<List<string>> groups) { groups.Where(names => names.Any(item => item.ToLower() == \"a\")); }", 0)]
    [InlineData("void Run(IEnumerable<string> names, string name) { names.Where(item => item.ToLower().StartsWith(name)); }", 2)]
    public void Findings_ForACultureTrapADatabaseTranslates_AreNone(string member, int count)
    {
        var probe = Listing(""" "presets":{"cultureTraps":true} """);

        Assert.Empty(probe.Errors(Class(member)));
        Assert.Equal(count, probe.Measured(Class(member)).Length);
    }

    [Fact]
    public void Findings_WhereEntriesDiffer_CarryEachItsOwnAction()
    {
        var probe = Listing(""" "apis":{"T:System.Random":true,"T:System.GC":"reject"} """);

        Assert.Equal([PolicyAction.Warn, PolicyAction.Reject], probe.Findings(Class("void Run(Random source) => GC.Collect();")).Select(static finding => finding.Action));
    }

    [Fact]
    public void Findings_ForIdsThatResolveToNothing_NamesEachOnceForTheList()
    {
        var options = PolicySettings.Parse("""{"policy":{"bans":{"apis":{"T:Gone.Api":true,"M:System.Console.Shout(*)":true,"M:System.DateTime.op_Subtraction(System.DateTime,System.DateTime)":true,"T:System.Random":true,"M:System.Console.Write(*)":true},"presets":{"newtonsoftJson":true}}}}""");
        var tree = CSharpSyntaxTree.ParseText("class Sample { }", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("Shop", [tree], new CodeRuleProbe(PolicyRule.BannedApis).References);
        var root = tree.GetRoot(TestContext.Current.CancellationToken);
        var context = new RuleContext(options, compilation.GetSemanticModel(tree)) { Compilations = [compilation] };

        Assert.True(CodeRuleScan.NeedsModel(root, options, "Sample.cs"));
        Assert.DoesNotContain(CodeRuleScan.Findings(root, context, null), static finding => finding.Rule is PolicyRule.BannedApis);
        Assert.Equal(
            [
                "bans.apis: M:System.Console.Shout(*) resolves to nothing in Shop, the one project checked",
                "bans.apis: M:System.DateTime.op_Subtraction(System.DateTime,System.DateTime) is an operator, which is not judged",
                "bans.apis: T:Gone.Api resolves to nothing in Shop, the one project checked",
            ],
            context.Notes.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("void Run() => _ = DateTime.Now;", "void Run() => Console.WriteLine(1);", 1)]
    [InlineData("void Run() => Console.WriteLine(1);", "void Run() => Console.WriteLine(2);", 0)]
    [InlineData("void Run() => Console.WriteLine(1);", "void Run() { Console.WriteLine(1); Console.WriteLine(2); }", 1)]
    public void Introduced_ForOneBannedApiInPlaceOfAnother_ChargesTheNewOne(string before, string after, int expected)
    {
        var probe = Listing(""" "presets":{"ambientClock":"reject","consoleOutput":"reject"} """);

        var introduced = PolicyGate.Introduced(probe.Findings(Class(before)), probe.Findings(Class(after)));

        Assert.Equal(Enumerable.Repeat("uses Console.WriteLine, which bans.presets.consoleOutput forbids", expected), introduced.Select(static finding => finding.Measured));
    }

    private static CodeRuleProbe Listing(string bans) =>
        new(PolicyRule.BannedApis) { Policy = "{\"policy\":{\"bans\":{" + bans + "}}}" };

    private static string Class(string member) =>
        "using System; using System.Collections.Generic; using System.Linq; using System.Threading; using System.Threading.Tasks; class Sample { " + member + " }";
}
