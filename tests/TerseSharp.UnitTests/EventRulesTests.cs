using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class EventRulesTests
{
    private const string Plain = "return a value, take a callback, or offer IDisposable Subscribe(Action handler), IObservable<T>, Channel<T> or IAsyncEnumerable<T>";

    private const string Subscribing = "using System; class Feed { public event EventHandler? Changed; public void Raise() => Changed?.Invoke(this, EventArgs.Empty); } class Sample { void Run(Feed feed) { feed.Changed += (_, _) => { }; } }";

    private static readonly CodeRuleProbe Declaring = new(PolicyRule.Events);

    private static readonly CodeRuleProbe Lambdas = new(PolicyRule.EventLambda);

    [Theory]
    [InlineData("public event EventHandler? Changed;", "declares the event Changed", Plain)]
    [InlineData("public event Action<int>? Moved;", "declares the event Moved", "return the int, take a callback, or offer IDisposable Subscribe(Action<int> handler), IObservable<int>, Channel<int> or IAsyncEnumerable<int>")]
    [InlineData("public event System.EventHandler<string>? Said;", "declares the event Said", "return the string, take a callback, or offer IDisposable Subscribe(Action<string> handler), IObservable<string>, Channel<string> or IAsyncEnumerable<string>")]
    [InlineData("public event EventHandler Custom { add { } remove { } }", "declares the event Custom", Plain)]
    [InlineData("interface IFeed { event EventHandler Changed; }", "declares the event Changed", Plain)]
    public void Findings_ForANewEvent_NameTheAlternatives(string member, string measured, string fix)
    {
        Assert.Empty(Declaring.Errors(Class(member)));
        Assert.Equal([(measured, fix)], Declaring.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    [Fact]
    public void Findings_ForTwoEventsInOneDeclaration_NamesEach() =>
        Assert.Equal(["declares the event Opened", "declares the event Closed"], Declaring.Measured(Class("public event Action? Opened, Closed;")));

    [Theory]
    [InlineData("class Model : System.ComponentModel.INotifyPropertyChanged { public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged; }")]
    [InlineData("class Command : System.Windows.Input.ICommand { public event EventHandler? CanExecuteChanged { add { } remove { } } public bool CanExecute(object? value) => true; public void Execute(object? value) { } }")]
    [InlineData("class Model : System.ComponentModel.INotifyPropertyChanged { event System.ComponentModel.PropertyChangedEventHandler? System.ComponentModel.INotifyPropertyChanged.PropertyChanged { add { } remove { } } }")]
    [InlineData("void Run(System.ComponentModel.INotifyPropertyChanged model, System.ComponentModel.PropertyChangedEventHandler handler) => model.PropertyChanged += handler;")]
    [InlineData("Action? changed; void Run() => changed?.Invoke();")]
    [InlineData("public event EventHandler Clicked { add => AddHandler(\"k\", value); remove => RemoveHandler(\"k\", value); } void AddHandler(string key, Delegate handler) { } void RemoveHandler(string key, Delegate handler) { }")]
    public void Findings_ForAnEventAContractDictates_IsSilent(string member)
    {
        Assert.Empty(Declaring.Errors(Class(member)));
        Assert.Empty(Declaring.Measured(Class(member)));
    }

    [Fact]
    public void Findings_ForAnOverride_FlagsOnlyTheBase()
    {
        var source = Class("abstract class Source { public abstract event EventHandler Changed; } class Feed : Source { public override event EventHandler Changed { add { } remove { } } }");

        Assert.Empty(Declaring.Errors(source));
        Assert.Equal(["declares the event Changed"], Declaring.Measured(source));
    }

    [Theory]
    [InlineData("feed.Changed -= (_, _) => { };")]
    [InlineData("feed.Changed -= delegate { };")]
    [InlineData("feed.Changed -= new EventHandler((_, _) => { });")]
    public void Findings_ForALambdaThatUnsubscribes_SaysItRemovesNothing(string statement)
    {
        var finding = Assert.Single(Lambdas.Findings(Run(statement)));

        Assert.Empty(Lambdas.Errors(Run(statement)));
        Assert.Equal("unsubscribes a new lambda from Changed, which removes nothing", finding.Measured);
        Assert.Equal("subscribe a named method, then write feed.Changed -= OnChanged", finding.Fix);
    }

    [Fact]
    public void Findings_ForALambdaThatSubscribes_OnlyWarns()
    {
        var probe = Lambdas with { Policy = """{"policy":{"rules":{"eventLambda":"reject"}}}""" };
        var finding = Assert.Single(probe.Findings(Run("feed.Changed += (_, _) => { };")));

        Assert.Equal("subscribes a lambda to Changed, which nothing can unsubscribe", finding.Measured);
        Assert.Equal("move it to a method, write feed.Changed += OnChanged and feed.Changed -= OnChanged where this object ends", finding.Fix);
        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal(PolicyAction.Reject, Assert.Single(probe.Findings(Run("feed.Changed -= (_, _) => { };"))).Action);
    }

    [Theory]
    [InlineData("feed.Changed += Handle; feed.Changed -= Handle;")]
    [InlineData("var own = new Feed(); own.Changed += (_, _) => { };")]
    [InlineData("Raised += (_, _) => { }; this.Raised += (_, _) => { };")]
    [InlineData("Feed? made = null; made = new Feed(); made.Changed += (_, _) => { };")]
    [InlineData("Action run = () => { }; run += () => { }; run -= () => { }; run();")]
    [InlineData("var total = 1; total += 2; total -= 1;")]
    [InlineData("EventHandler handler = (_, _) => { }; feed.Changed += handler; feed.Changed -= handler;")]
    public void Findings_ForASubscriptionThatCanEnd_IsSilent(string statements)
    {
        Assert.Empty(Lambdas.Errors(Run(statements)));
        Assert.Empty(Lambdas.Measured(Run(statements)));
    }

    [Theory]
    [InlineData("Feed? held; void Run() { held = new Feed(); held.Changed += (_, _) => { }; }", 0)]
    [InlineData("readonly Feed held = new Feed(); void Run() { held.Changed += (_, _) => { }; }", 0)]
    [InlineData("static void Run(Feed feed) { feed.Changed += (_, _) => { }; }", 0)]
    [InlineData("void Run(Feed feed) { var other = feed; other.Changed += (_, _) => { }; }", 1)]
    [InlineData("void Run(Feed feed) { var other = feed; other = new Feed(); other.Changed += (_, _) => { }; }", 1)]
    [InlineData("Feed? held; void Set(Feed feed) => held = feed; void Run() { held!.Changed += (_, _) => { }; }", 1)]
    public void Findings_ForALambdaOnAPublisher_DependOnWhoCreatedIt(string member, int count)
    {
        var source = Class(member + " sealed class Feed { public event EventHandler? Changed; public void Raise() => Changed?.Invoke(this, EventArgs.Empty); }");

        Assert.Empty(Lambdas.Errors(source));
        Assert.Equal(count, Lambdas.Measured(source).Length);
    }

    [Fact]
    public void Findings_ForALambdaInMain_IsSilent()
    {
        const string Source = "using System; class Program { static void Main() { Console.CancelKeyPress += (_, _) => { }; } }";

        Assert.Empty(Lambdas.Errors(Source));
        Assert.Empty(Lambdas.Measured(Source));
    }

    [Fact]
    public void Judge_InATestProject_LeavesTheSubscriptionAlone()
    {
        using var workspace = new AdhocWorkspace();
        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var tree = CSharpSyntaxTree.ParseText(Subscribing, cancellationToken: TestContext.Current.CancellationToken);
        var model = CSharpCompilation.Create("events", [tree], Lambdas.References).GetSemanticModel(tree);
        var added = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<AssignmentExpressionSyntax>().Single();
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), model);
        var judge = EventLambdaShapes.Rules.Single(static rule => rule.Kinds.Contains(SyntaxKind.AddAssignmentExpression));

        Assert.Single(judge.Judge(added, context));
        Assert.Empty(judge.Judge(added, context with { Project = tests }));
    }

    private static string Class(string member) => "using System; class Sample { " + member + " }";

    private static string Run(string statements) => Class("event EventHandler? Raised; void Run(Feed feed) { " + statements + " } void Handle(object? sender, EventArgs args) => Raised?.Invoke(sender, args); sealed class Feed { public event EventHandler? Changed; public void Raise() => Changed?.Invoke(this, EventArgs.Empty); }");
}
