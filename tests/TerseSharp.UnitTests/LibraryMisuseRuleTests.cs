using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LibraryMisuseRuleTests
{
    private const string NeverOpens = "builds a new circuit breaker on every call of Run, so it never stops a call";

    private const string LeavesGrain = "ConfigureAwait(false) leaves the grain, so the code after it runs beside other calls of the same grain";

    private const string OutsideGrain = "the callback of this Timer runs outside the grain, beside its other calls";

    private const string AsyncValidator = "sealed class OrderValidator : AbstractValidator<Shop.Order> { public OrderValidator() { RuleFor(order => order.Name).NotEmpty().MustAsync((name, token) => Task.FromResult(true)); } } ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.LibraryMisuse) { Others = TestLibraryStubs.Libraries };

    [Theory]
    [InlineData("void Run() { Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)).Execute(() => Console.Clear()); }", NeverOpens, "build it once, in a static readonly field or a singleton, and call Execute on that one")]
    [InlineData("async Task Run() { var breaker = Policy.Handle<Exception>().CircuitBreakerAsync(2, TimeSpan.FromMinutes(1)); await breaker.ExecuteAsync(() => Task.CompletedTask); }", NeverOpens, "build it once, in a static readonly field or a singleton, and call ExecuteAsync on that one")]
    [InlineData("void Run() { new ResiliencePipelineBuilder().AddCircuitBreaker().Build().Execute(() => Console.Clear()); }", NeverOpens, "build it once, in a static readonly field or a singleton, and call Execute on that one")]
    [InlineData("Task Run(Policy policy) => policy.Execute(async () => await Task.Yield());", "policy.Execute is over when the task is created, so a failure inside the task is neither handled nor retried", "build the policy with an Async method such as WaitAndRetryAsync, then await policy.ExecuteAsync(...)")]
    [InlineData("object Run(Policy policy) => policy.ExecuteAndCapture(() => Task.CompletedTask);", "policy.ExecuteAndCapture is over when the task is created, so a failure inside the task is neither handled nor retried", "build the policy with an Async method such as WaitAndRetryAsync, then await policy.ExecuteAndCaptureAsync(...)")]
    [InlineData("Task Run(ResiliencePipeline pipeline) => pipeline.Execute(() => Task.CompletedTask);", "pipeline.Execute is over when the task is created, so a failure inside the task is neither handled nor retried", "await pipeline.ExecuteAsync(...)")]
    public void Findings_ForAPolicyThatDoesNothing_SayWhy(string member, string measured, string fix) => AssertFinding(Member(member), measured, fix);

    [Theory]
    [InlineData("static readonly Policy Breaker = Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)); void Run() => Breaker.Execute(() => Console.Clear());")]
    [InlineData("Policy Run() { var breaker = Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)); return breaker; }")]
    [InlineData("void Run() { var breaker = Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)); for (var at = 0; at < 4; at++) breaker.Execute(() => Console.Clear()); }")]
    [InlineData("void Run() { var breaker = Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)); breaker.Execute(() => Console.Clear()); breaker.Execute(() => Console.Clear()); }")]
    [InlineData("void Run(Policy retry) { var breaker = Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)); retry.Execute(() => breaker.Execute(() => Console.Clear())); }")]
    [InlineData("static void Main() { Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)).Execute(() => Console.Clear()); }")]
    [InlineData("sealed class FactAttribute : Attribute { } [Fact] void Run() { Policy.Handle<Exception>().CircuitBreaker(2, TimeSpan.FromMinutes(1)).Execute(() => Console.Clear()); }")]
    [InlineData("void Run() { new ResiliencePipelineBuilder().AddRetry().AddCircuitBreaker().Build().Execute(() => Console.Clear()); }")]
    [InlineData("void Run() { Policy.Handle<Exception>().Retry(2).Execute(() => Console.Clear()); }")]
    [InlineData("int Run(Policy policy) => policy.Execute(() => 4);")]
    [InlineData("Task Run(AsyncPolicy policy) => policy.ExecuteAsync(async () => await Task.Yield());")]
    [InlineData("Task Run(Polly.Utils.Pipeline.Component component) => component.Execute(() => Task.CompletedTask);")]
    [InlineData("sealed class Command { public Task Execute(Func<Task> work) => work(); } Task Run(Command command) => command.Execute(() => Task.CompletedTask);")]
    public void Findings_ForAPolicyThatWorks_AreNone(string member) => AssertSilent(Member(member));

    [Theory]
    [InlineData("object Run(OrderValidator validator, Shop.Order order) => validator.Validate(order);", "OrderValidator has an async rule (MustAsync), so Validate throws", "make Run async and await validator.ValidateAsync(order)")]
    [InlineData("async Task Run(Shop.Order order) { await Task.Yield(); new OrderValidator().Validate(order); }", "OrderValidator has an async rule (MustAsync), so Validate throws", "await new OrderValidator().ValidateAsync(order)")]
    public void Findings_ForASynchronousCallOfAsyncRules_NameTheRule(string member, string measured, string fix) => AssertFinding(Member(AsyncValidator + member), measured, fix);

    [Theory]
    [InlineData(AsyncValidator + "async Task Run(OrderValidator validator, Shop.Order order) => await validator.ValidateAsync(order);")]
    [InlineData(AsyncValidator + "object Run(IValidator<Shop.Order> validator, Shop.Order order) => validator.Validate(order);")]
    [InlineData(AsyncValidator + "object Run(OrderValidator validator, ValidationContext<Shop.Order> context) => validator.Validate(context);")]
    [InlineData("sealed class NameValidator : AbstractValidator<Shop.Order> { public NameValidator() { RuleFor(order => order.Name).NotEmpty(); } } object Run(NameValidator validator, Shop.Order order) => validator.Validate(order);")]
    [InlineData("sealed class SetValidator : AbstractValidator<Shop.Order> { public SetValidator() { RuleSet(\"late\", () => { RuleFor(order => order.Name).MustAsync((name, token) => Task.FromResult(true)); }); } } object Run(SetValidator validator, Shop.Order order) => validator.Validate(order);")]
    [InlineData("sealed class OneValidator : AbstractValidator<Shop.Order> { public OneValidator() { RuleFor(order => order.Name).NotEmpty().NotNull().When(order => order.IsPaid); } }")]
    [InlineData("sealed class BothValidator : AbstractValidator<Shop.Order> { public BothValidator() { RuleFor(order => order.Name).NotEmpty().When(order => order.IsPaid).WithMessage(\"late\").When(order => order.IsOpen); } }")]
    [InlineData("sealed class OwnValidator : AbstractValidator<Shop.Order> { public OwnValidator() { RuleFor(order => order.Name).NotEmpty().When(order => order.IsPaid).NotNull().When(order => order.IsOpen, ApplyConditionTo.CurrentValidator); } }")]
    public void Findings_ForAValidatorThatWorks_AreNone(string member) => AssertSilent(Member(member));

    [Theory]
    [InlineData("sealed class Cart : Grain { int total; public async Task Add(Task work) { await work.ConfigureAwait(false); total++; } }", LeavesGrain, "await work")]
    [InlineData("sealed class Cart : IGrain { int total; public async Task Add(Task<int> work) { total += await work.ConfigureAwait(false); total++; } }", LeavesGrain, "await work")]
    [InlineData("sealed class Cart : Grain { readonly Timer timer = new Timer(_ => { }, null, 0, 1000); }", OutsideGrain, "RegisterTimer(...), whose callback runs inside the grain")]
    [InlineData("sealed class Cart : Grain { Timer? timer; public void Start() { timer = new(_ => { }, null, 0, 1000); } }", OutsideGrain, "RegisterTimer(...), whose callback runs inside the grain")]
    [InlineData("void Run(ILogger logger) { logger.BeginScope(\"order\"); logger.LogInformation(\"paid\"); }", "nothing closes the scope of logger.BeginScope, so later log lines carry it too", "using var scope = logger.BeginScope(\"order\")")]
    [InlineData("void Run(ILogger logger) => logger.BeginScope(\"order\");", "nothing closes the scope of logger.BeginScope, so later log lines carry it too", "using var scope = logger.BeginScope(\"order\")")]
    [InlineData("void Run(ILogger? logger) { _ = logger?.BeginScope(\"order\"); }", "nothing closes the scope of logger.BeginScope, so later log lines carry it too", "using var scope = logger.BeginScope(\"order\")")]
    public void Findings_ForAGrainOrAScope_SayWhatHappens(string member, string measured, string fix) => AssertFinding(Member(member), measured, fix);

    [Fact]
    public void Findings_ForATimerInANewerOrleans_NameTheGrainTimer()
    {
        var newer = Probe with { Others = [.. TestLibraryStubs.Libraries, TestLibraryStubs.GrainTimers] };
        var source = Member("sealed class Cart : Grain { readonly Timer timer = new(_ => { }, null, 0, 1000); }");

        Assert.Empty(newer.Errors(source));
        Assert.Equal("this.RegisterGrainTimer(...), whose callback runs inside the grain", Assert.Single(newer.Findings(source)).Fix);
    }

    [Theory]
    [InlineData("sealed class Cart : IDisposable { int total; public void Dispose() { } public async Task Add(Task work) { await work.ConfigureAwait(false); total++; } }")]
    [InlineData("sealed class Cart : Grain { int total; public async Task Add(Task work) { await work.ConfigureAwait(true); total++; } }")]
    [InlineData("sealed class Cart : Grain { public async Task<int> Add(Task<int> work) { return await work.ConfigureAwait(false); } }")]
    [InlineData("sealed class Cart : Grain { int total; public async Task Add(Task work) { total++; await work.ConfigureAwait(false); } }")]
    [InlineData("sealed class Cart : Grain { int total; public async Task Add(Task work) { await Task.Run(async () => { await work.ConfigureAwait(false); Console.Clear(); }); total++; } }")]
    [InlineData("sealed class Cart : IDisposable { readonly Timer timer = new Timer(_ => { }, null, 0, 1000); public void Dispose() => timer.Dispose(); }")]
    [InlineData("void Run(ILogger logger) { using (logger.BeginScope(\"order\")) { logger.LogInformation(\"paid\"); } }")]
    [InlineData("void Run(ILogger logger) { using var scope = logger.BeginScope(\"order\"); logger.LogInformation(\"paid\"); }")]
    [InlineData("sealed class Parser { public void BeginScope(string name) { } } void Run(Parser parser) { parser.BeginScope(\"order\"); }")]
    public void Findings_ForAGrainOrAScopeThatWorks_AreNone(string member) => AssertSilent(Member(member));

    [Theory]
    [InlineData("int Run() { using var channel = GrpcChannel.ForAddress(\"https://shop.test\"); var greeter = new Shop.Greeter(channel); return greeter.Greet(); }", "opens a new gRPC connection for channel on every call", "keep one channel in a field, or register the client with AddGrpcClient, a channel is safe to share")]
    [InlineData("int Run() { var channel = GrpcChannel.ForAddress(\"https://shop.test\"); return new Shop.Greeter(channel).Greet(); }", "opens a new gRPC connection for channel on every call", "keep one channel in a field, or register the client with AddGrpcClient, a channel is safe to share")]
    [InlineData("sealed class PaidValidator : AbstractValidator<Shop.Order> { public PaidValidator() { RuleFor(order => order.Name).NotEmpty().When(order => order.IsPaid).NotNull().When(order => order.IsOpen); } }", "the second When also decides whether NotEmpty runs, a condition covers every rule before it", "When(order => order.IsOpen, ApplyConditionTo.CurrentValidator)")]
    public void Findings_ForACallThatIsOftenWrong_Warn(string member, string measured, string fix) => AssertWarning(Member(member), measured, fix);

    [Fact]
    public void Findings_ForAClientMadeFromItself_End() =>
        Assert.Empty(Probe.Measured(Member("int Run() { var channel = GrpcChannel.ForAddress(\"https://shop.test\"); Shop.Greeter greeter = new Shop.Greeter(greeter, channel); return 4; }")));

    [Theory]
    [InlineData("GrpcChannel? channel; void Run() { channel = GrpcChannel.ForAddress(\"https://shop.test\"); }")]
    [InlineData("GrpcChannel Run() { var channel = GrpcChannel.ForAddress(\"https://shop.test\"); return channel; }")]
    [InlineData("Shop.Greeter Run() { var channel = GrpcChannel.ForAddress(\"https://shop.test\"); var greeter = new Shop.Greeter(channel); return greeter; }")]
    [InlineData("void Run(Action<object> register) { var channel = GrpcChannel.ForAddress(\"https://shop.test\"); register(channel); }")]
    [InlineData("static void Main() { using var channel = GrpcChannel.ForAddress(\"https://shop.test\"); new Shop.Greeter(channel).Greet(); }")]
    public void Findings_ForAChannelThatIsKept_AreNone(string member) => AssertSilent(Member(member));

    private static void AssertFinding(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertWarning(string source, string measured, string fix)
    {
        var refusing = Probe with { Policy = """{"policy":{"rules":{"libraryMisuse":{"action":"reject"}}}}""" };

        Assert.Empty(refusing.Errors(source));

        var finding = Assert.Single(refusing.Findings(source));

        Assert.Equal((measured, fix, PolicyAction.Warn), (finding.Measured, finding.Fix, finding.Action));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Member(string member) => TestLibraryStubs.LibraryUsings + "public sealed class Sample { " + member + " }\n";
}
