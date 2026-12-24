using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyDelegateRuleTests
{
    private const string SamplePath = "Sample.cs";

    [Theory]
    [InlineData("Func<string> Get(bool on) { if (on) return on ? static () => First : static () => Second; return Named; }", "Func<string>")]
    [InlineData("Action Get() => () => Run();", "Action")]
    [InlineData("System.Func<int, int> Get(int left) => right => left + right;", "System.Func<int, int>")]
    [InlineData("Func<string>? Get(int kind) => kind switch { 1 => delegate { return Name(); }, _ => null };", "Func<string>?")]
    [InlineData("Func<int> Get() => cached ?? (() => Load());", "Func<int>")]
    [InlineData("Func<int> Get() => cached ??= () => Load();", "Func<int>")]
    public void Inspect_ForAMethodReturningALambdaAsADelegate_ReportsDelegateReturn(string method, string type)
    {
        var finding = Assert.Single(Findings(PolicyRule.DelegateReturn, Class(method)));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("TERSE118  Sample.cs:1  Sample.Get  returns a lambda as " + type + " instead of a value or a named method", finding.Render());
    }

    [Theory]
    [InlineData("string Get() => \"x\";")]
    [InlineData("Func<string> Get() => Named;")]
    [InlineData("Func<string> Get() => cache.GetOrAdd(key, static key => Build(key));")]
    [InlineData("Expression<Func<int, bool>> Get() => value => value > 1;")]
    [InlineData("System.Linq.Expressions.Expression<Func<int>> Get() { return () => 1; }")]
    [InlineData("async Task<Func<int>> Get() { await Wait(); return () => Load(); }")]
    [InlineData("Func<int> Get() { items.ForEach(item => { Func<int> Inner() { return () => Load(); } }); return Named; }")]
    [InlineData("void Get() { items.Select(item => item.Name).ToList(); }")]
    [InlineData("Rule Get() => value => value > 1;")]
    [InlineData("TooltipSource Get() => () => Name();")]
    [InlineData("Func<int> Get() => new Func<int>(() => Load());")]
    public void Inspect_ForAMethodThatReturnsNoLambdaAsADelegate_ReportsNoDelegateReturn(string method) =>
        Assert.Empty(Findings(PolicyRule.DelegateReturn, Class(method)));

    [Theory]
    [InlineData("() => \"x\"", "\"x\"")]
    [InlineData("static () => Limit", "Limit")]
    [InlineData("() => -1", "-1")]
    [InlineData("() => (null!)", "null")]
    [InlineData("() => { return true; }", "true")]
    [InlineData("delegate () { return 5; }", "5")]
    public void Inspect_ForAParameterlessLambdaThatOnlyWrapsAConstant_ReportsConstantLambda(string lambda, string shown)
    {
        var finding = Assert.Single(Findings(PolicyRule.ConstantLambda, Class("const int Limit = 5; void Run() => Use(" + lambda + ");")));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("TERSE119  Sample.cs:1  Sample.Run  a lambda that only returns " + shown + " instead of the value itself", finding.Render());
    }

    [Theory]
    [InlineData("_ => true")]
    [InlineData("(left, right) => 0")]
    [InlineData("delegate { return 5; }")]
    [InlineData("() => field")]
    [InlineData("() => Strings.Build")]
    [InlineData("() => Load()")]
    [InlineData("() => new List<int>()")]
    [InlineData("() => { Log(); return 5; }")]
    public void Inspect_ForALambdaThatTakesArgumentsOrComputes_ReportsNoConstantLambda(string lambda) =>
        Assert.Empty(Findings(PolicyRule.ConstantLambda, Class("int field; void Run() => Use(" + lambda + ");")));

    [Theory]
    [InlineData("void Run(int Limit) => Use(() => Limit);")]
    [InlineData("void Run() { var Limit = Load(); Use(() => Limit); }")]
    [InlineData("void Run() { foreach (var Limit in items) Use(() => Limit); }")]
    [InlineData("void Run() { try { Load(); } catch (Exception Limit) { Use(() => Limit); } }")]
    [InlineData("object Run() => from Limit in items select Use(() => Limit);")]
    [InlineData("class Inner { int Limit = Load(); void Run() => Use(() => Limit); }")]
    public void Inspect_ForALambdaOverANameThatHidesAConstantOfItsType_ReportsNoConstantLambda(string method) =>
        Assert.Empty(Findings(PolicyRule.ConstantLambda, Class("const int Limit = 5; " + method)));

    [Fact]
    public void Inspect_ForAConstantLambdaOverAMultiLineLiteral_KeepsTheFindingOnOneLine() =>
        Assert.Equal("a lambda that only returns @\"first...", Assert.Single(Findings(PolicyRule.ConstantLambda, Class("void Run() => Use(() => @\"first\nsecond\");"))).Measured);

    [Fact]
    public void Inspect_WithASemanticModel_ResolvesAConstantDeclaredInAnotherFileAndLeavesAReadonlyFieldAlone()
    {
        var sample = CSharpSyntaxTree.ParseText("class Sample { System.Func<int> limit = () => Defaults.Limit; System.Func<int> shared = () => Defaults.Shared; System.Func<System.DayOfWeek> day = () => System.DayOfWeek.Monday; }", cancellationToken: TestContext.Current.CancellationToken);
        var defaults = CSharpSyntaxTree.ParseText("static class Defaults { public const int Limit = 5; public static readonly int Shared = 6; }", cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("probe", [sample, defaults], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var options = Only(PolicyRule.ConstantLambda);
        var root = sample.GetRoot(TestContext.Current.CancellationToken);

        Assert.Empty(PolicyService.Inspect(root, SamplePath, options));
        Assert.Equal(["Sample.limit", "Sample.day"], PolicyService.Inspect(root, SamplePath, options, compilation.GetSemanticModel(sample)).Select(finding => finding.Declaration));
    }

    [Theory]
    [InlineData("() => Defaults.Limit", true)]
    [InlineData("() => Limit", true)]
    [InlineData("() => 5", false)]
    [InlineData("item => item.Name", false)]
    public void NamesConstant_IsTrueOnlyForAParameterlessLambdaOverANameWhileTheRuleIsOn(string lambda, bool expected)
    {
        var root = Root(Class("void Run() => Use(" + lambda + ");"));

        Assert.Equal(expected, PolicyService.NamesConstant(root, SamplePath, Only(PolicyRule.ConstantLambda)));
        Assert.False(PolicyService.NamesConstant(root, SamplePath, PolicyOptions.Off.Effective));
    }

    [Theory]
    [InlineData("EventHandler handler = (sender, args) => Refresh(); source.Changed += handler; source.Changed -= handler;")]
    [InlineData("var handler = () => Refresh(); Register(handler);")]
    [InlineData("var handler = () => Refresh(); return handler;")]
    [InlineData("var handler = () => Refresh(); source.Callback = handler;")]
    [InlineData("Action handler = on ? () => Refresh() : () => Clear(); Register((handler), 1);")]
    [InlineData("Action handler = delegate { Refresh(); }; new Timer(handler);")]
    [InlineData("EventHandler handler = null; handler = (sender, args) => { source.Changed -= handler; Refresh(); }; source.Changed += handler;")]
    [InlineData("switch (on) { case true: Action handler = () => Refresh(); Register(handler); break; }")]
    [InlineData("Action handler = on ? () => Refresh() : null; Register(handler);")]
    [InlineData("Action handler = on switch { true => () => Refresh(), _ => throw new InvalidOperationException() }; Register(handler);")]
    [InlineData("var handler = () => Refresh(); Register(handler); Register(source.handler); Register(handler: handler); return new Options { handler = handler };")]
    [InlineData("var handler = () => Refresh(); Log(nameof(handler)); Register(handler);")]
    [InlineData("Action handler = () => Refresh(); Register(handler!);")]
    [InlineData("Action handler = () => Refresh(); Register([handler]);")]
    [InlineData("Action handler = null; handler ??= () => Refresh(); Register(handler);")]
    public void Inspect_ForALambdaLocalThatIsOnlySubscribedOrPassedOn_ReportsLambdaLocalOnce(string body)
    {
        var finding = Assert.Single(Findings(PolicyRule.LambdaLocal, Class("object Run(bool on) { " + body + " }")));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("TERSE120  Sample.cs:1  Sample.Run.handler  lambda local 'handler' is only handed on instead of a named method", finding.Render());
    }

    [Theory]
    [InlineData("source.Changed += (sender, args) => Refresh(); Register(() => Refresh()); items.Where(item => item > 1);")]
    [InlineData("var handler = () => Refresh(); handler();")]
    [InlineData("var handler = () => Refresh(); Register(handler); handler.Invoke();")]
    [InlineData("var handler = () => Refresh();")]
    [InlineData("var handler = () => Refresh(); Swap(ref handler);")]
    [InlineData("var handler = () => Refresh(); handler += Clear; Register(handler);")]
    [InlineData("Action handler = Refresh; Register(handler);")]
    [InlineData("Action handler = Refresh; if (on) handler = () => Clear(); Register(handler);")]
    [InlineData("Expression<Func<int, bool>> handler = value => value > 1; Register(handler);")]
    [InlineData("var handler = () => Refresh(); Register(source.handler); Register(handler: 1);")]
    [InlineData("string handler = null; Register(handler);")]
    [InlineData("var handler = given ?? (() => Refresh()); Register(handler);")]
    [InlineData("Action handler = on ? Refresh : () => Clear(); Register(handler);")]
    [InlineData("Action handler = on switch { true => Refresh, _ => () => Clear() }; Register(handler);")]
    [InlineData("var handler = () => Refresh(); Log(nameof(handler));")]
    [InlineData("var handler = new Timer(() => Refresh()); Register(handler);")]
    [InlineData("Rule handler = value => value > 1; Register(handler);")]
    [InlineData("Action handler = null; handler ??= Refresh; Register(handler);")]
    [InlineData("var handler = () => Refresh(); handler!();")]
    public void Inspect_ForALambdaThatIsNotALocalOnlyHandedOn_ReportsNoLambdaLocal(string body) =>
        Assert.Empty(Findings(PolicyRule.LambdaLocal, Class("void Run(bool on) { " + body + " }")));

    [Fact]
    public void Inspect_ForALambdaLocalOfATopLevelProgram_ReportsNoLambdaLocalBecauseNoTypeCouldHoldTheMethod() =>
        Assert.Empty(Findings(PolicyRule.LambdaLocal, "var handler = () => Refresh(); Register(handler);"));

    [Fact]
    public void Inspect_ForLocalFunctions_ReportsEachOneByName()
    {
        var findings = Findings(PolicyRule.LocalFunctions, Class("int Run() { return Twice(1); static int Twice(int value) => Add(value, value); static int Add(int left, int right) { return left + right; } }"));

        Assert.All(findings, finding => Assert.Equal(PolicyAction.Warn, finding.Action));
        Assert.Equal(
            ["TERSE121  Sample.cs:1  Sample.Run  local function 'Twice' instead of a private method", "TERSE121  Sample.cs:1  Sample.Run  local function 'Add' instead of a private method"],
            findings.Select(finding => finding.Render()));
    }

    [Theory]
    [InlineData("Run(); static void Run() { }")]
    [InlineData("try { Run(); static void Run() { } } finally { }")]
    public void Inspect_ForAFunctionOfATopLevelProgram_ReportsNoLocalFunctionBecauseNoTypeCouldHoldIt(string program) =>
        Assert.Empty(Findings(PolicyRule.LocalFunctions, program));

    [Fact]
    public void Introduced_ForAMemberThatAlreadyHeldALocalFunction_ChargesOnlyTheSecondOne()
    {
        var before = Findings(PolicyRule.LocalFunctions, Class("void Run() { First(); void First() { } }"));
        var after = Findings(PolicyRule.LocalFunctions, Class("void Run() { First(); Second(); void First() { } void Second() { } }"));

        Assert.Empty(PolicyGate.Introduced(before, before));
        Assert.Equal("local function 'Second'", Assert.Single(PolicyGate.Introduced(before, after)).Measured);
    }

    [Fact]
    public void Parse_WithAnEmptyPolicySection_WarnsOnTheFourDelegateRulesAndEachKeyTurnsItsOwnRuleOff()
    {
        (string Key, PolicyRule Rule)[] added =
            [("delegateReturn", PolicyRule.DelegateReturn), ("constantLambda", PolicyRule.ConstantLambda), ("lambdaLocal", PolicyRule.LambdaLocal), ("localFunctions", PolicyRule.LocalFunctions)];

        Assert.All(added, entry =>
        {
            Assert.Equal(PolicyAction.Warn, PolicySettings.Parse("""{"policy":{}}""").Limit(entry.Rule).Action);
            Assert.Equal(PolicyAction.Reject, PolicySettings.Parse("{\"policy\":{\"rules\":{\"" + entry.Key + "\":{\"action\":\"reject\"}}}}").Limit(entry.Rule).Action);
            Assert.Equal(PolicyAction.Off, PolicySettings.Parse("{\"policy\":{\"rules\":{\"" + entry.Key + "\":false}}}").Limit(entry.Rule).Action);
        });
    }

    [Fact]
    public void Inspect_WithNoCheckedInPolicy_LeavesTheDelegateRulesOff()
    {
        var root = Root(Class("Func<int> Run() { Action handler = () => Stop(); Register(handler); void Stop() { } return () => 5; }"));
        PolicyRule[] added = [PolicyRule.DelegateReturn, PolicyRule.ConstantLambda, PolicyRule.LambdaLocal, PolicyRule.LocalFunctions];

        Assert.DoesNotContain(PolicyService.Inspect(root, SamplePath, PolicyOptions.Off.Effective), finding => added.Contains(finding.Rule));
        Assert.All(added, rule => Assert.Single(PolicyService.Inspect(root, SamplePath, PolicyOptions.Defaults), finding => finding.Rule == rule));
    }

    [Theory]
    [InlineData("Rule Get() => value => value > 1;", 0)]
    [InlineData("Handler Get() => () => Refresh();", 1)]
    [InlineData("TooltipSource? Get(int kind) => kind switch { 1 => delegate { return \"x\"; }, _ => null };", 1)]
    [InlineData("Func<int> Get() => new Func<int>(() => Load());", 1)]
    [InlineData("Func<int> Get() => new(() => Load());", 1)]
    [InlineData("Lazy<int> Get() => new Lazy<int>(() => Load());", 0)]
    [InlineData("OrderEventHandler Get() => new OrderEventHandler(() => Load());", 0)]
    public void Inspect_WithASemanticModel_JudgesAReturnedLambdaByTheTypeTheMethodDeclares(string method, int expected) =>
        Assert.Equal(expected, Modelled(PolicyRule.DelegateReturn, method).Count);

    [Theory]
    [InlineData("var handler = new EventHandler((sender, args) => Refresh()); Register(handler);", 1)]
    [InlineData("EventHandler handler = new((sender, args) => Refresh()); Register(handler);", 1)]
    [InlineData("Handler handler = () => Refresh(); Register(handler);", 1)]
    [InlineData("var handler = new OrderEventHandler(() => Load()); Register(handler);", 0)]
    [InlineData("var handler = new System.Threading.Timer(_ => Refresh()); Register(handler);", 0)]
    [InlineData("var handler = new Action(Refresh); Register(handler);", 0)]
    [InlineData("Rule handler = value => value > 1; Register(handler);", 0)]
    public void Inspect_WithASemanticModel_JudgesALambdaLocalByTheTypeItHolds(string body, int expected) =>
        Assert.Equal(expected, Modelled(PolicyRule.LambdaLocal, "void Run() { " + body + " }").Count);

    private static IReadOnlyList<PolicyFinding> Modelled(PolicyRule rule, string member)
    {
        var tree = CSharpSyntaxTree.ParseText(
            "using System; using Handler = System.Action; using Rule = System.Linq.Expressions.Expression<System.Func<int, bool>>; "
            + Class("void Refresh() { } int Load() => 1; void Register(object value) { } " + member)
            + " delegate string TooltipSource(); class OrderEventHandler { public OrderEventHandler(Func<int> load) { } }");
        var compilation = CSharpCompilation.Create("probe", [tree], References());

        return PolicyService.Inspect(tree.GetRoot(), SamplePath, Only(rule), compilation.GetSemanticModel(tree));
    }

    private static MetadataReference[] References() =>
        [.. new[] { typeof(object).Assembly, typeof(System.Linq.Expressions.Expression).Assembly, System.Reflection.Assembly.Load("System.Runtime") }.Select(static assembly => MetadataReference.CreateFromFile(assembly.Location))];

    private static IReadOnlyList<PolicyFinding> Findings(PolicyRule rule, string source) =>
        PolicyService.Inspect(Root(source), SamplePath, Only(rule));

    private static SyntaxNode Root(string source) => CSharpSyntaxTree.ParseText(source).GetRoot();

    private static string Class(string members) => "class Sample { " + members + " }";

    private static PolicyOptions Only(PolicyRule rule) => PolicyOptions.Defaults with
    {
        Rules = PolicyRules.All.ToFrozenDictionary(
            info => info.Rule,
            info => new PolicyLimit(info.Rule == rule ? info.Action : PolicyAction.Off, info.Default)),
    };

    [Theory]
    [InlineData("Rule Get() => value => value > 1;", true)]
    [InlineData("Func<int> Get() => new Func<int>(() => Load());", true)]
    [InlineData("void Run() { var handler = new EventHandler((sender, args) => Refresh()); Register(handler); }", true)]
    [InlineData("void Run() => Register(() => Limit);", true)]
    [InlineData("Func<int> Get() => Load;", false)]
    [InlineData("Expression<Func<int>> Get() => () => Load();", false)]
    [InlineData("void Run() => Register(() => Load());", false)]
    public void NeedsModel_IsTrueOnlyWhereAFindingHangsOnAType(string member, bool expected)
    {
        var root = Root(Class("const int Limit = 5; " + member));

        Assert.Equal(expected, PolicyService.NeedsModel(root, SamplePath, PolicyOptions.Defaults));
        Assert.False(PolicyService.NeedsModel(root, SamplePath, PolicyOptions.Off.Effective));
    }
}
