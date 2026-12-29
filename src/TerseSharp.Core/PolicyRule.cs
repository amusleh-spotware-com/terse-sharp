using System.Collections.Immutable;

namespace TerseSharp.Core;

public enum PolicyAction
{
    Off,
    Warn,
    Reject
}

public enum PolicyRule
{
    CognitiveComplexity,
    MethodStatements,
    TypeMethods,
    ConstructorDependencies,
    ParameterCount,
    MethodNameLength,
    MeaninglessSuffix,
    Naming,
    AsyncVoid,
    ComplexCondition,
    ChainedReferences,
    NestingDepth,
    Comments,
    XmlDocs,
    CodeHealth,
    DuplicatedLiterals,
    FieldsPerType,
    LocalsPerMethod,
    DelegateReturn,
    ConstantLambda,
    LambdaLocal,
    LocalFunctions,
    StringEquality,
    CultureDefault,
    BlockingWait,
    AsyncShape,
    CancellationToken,
    AcceptToken,
    ExplicitNoToken,
    ExceptionShape,
    CatchAll,
    ExceptionFlow,
    LifetimeAndLocks,
    KeptAlive,
    Undisposed,
    EventLambda,
    IgnoredOrWrongValue,
    SuspiciousCode,
    Suppressions,
    NullForgiving,
    CalendarMath,
    DateEqualityAndZones,
    DateText,
    BranchShape,
    CopyToLook,
    ExtraCopy,
    LinqWaste,
    PerCallFactory,
    ModernApi,
    SecurityBasics,
    Inheritance,
    SealedByDefault,
    ClosedByDefault,
    ImmutableData,
    FunctionalCore,
    ErrorsAsResults,
    FrameworkMisuse,
    Blazor,
    AspNetCore,
    EfCore,
    Unity,
    AotSafety,
    SourceGenerator,
    BannedApis,
    BannedConstructs,
    Events,
    TestStrength,
    LibraryMisuse,
    WebSecurity,
    ResourceLimits,
    UiCode,
    XamlRules,
    BannedText,
    ProtectedPaths,
    StableNumbers,
    PairedCalls,
    BaseCalls,
    TypeContracts,
    MemberOrder,
    MemberSpacing,
    Analyzer,
}

public sealed record PolicyLimit(PolicyAction Action, int Value);

public sealed record PolicyRuleInfo(PolicyRule Rule, string Id, string Key, int Default, PolicyAction Action, string Remedy)
{
    public PolicyGroup Group { get; init; }

    public bool OptIn { get; init; }

    public ImmutableArray<string> Settings { get; init; } = [];
}

public static class PolicyRules
{
    public static IReadOnlyList<PolicyRuleInfo> All { get; } =
        [
            new(PolicyRule.CognitiveComplexity, "TERSE100", "cognitiveComplexity", 150, PolicyAction.Warn,
                "split the member - each extracted part must be a real concept with a domain name, not DoThingPart1"),
            new(PolicyRule.MethodStatements, "TERSE101", "methodStatements", 10, PolicyAction.Warn,
                "extract a well-named helper; the statement count is what ReSharper's MaximumMethodStatements counts"),
            new(PolicyRule.TypeMethods, "TERSE102", "typeMethods", 10, PolicyAction.Warn,
                "the type has more than one reason to change - split it"),
            new(PolicyRule.ConstructorDependencies, "TERSE103", "constructorDependencies", 5, PolicyAction.Warn,
                "group the dependencies behind one collaborator, or split the type"),
            new(PolicyRule.ParameterCount, "TERSE104", "parameterCount", 5, PolicyAction.Warn,
                "introduce a parameter object naming the concept the arguments share"),
            new(PolicyRule.MethodNameLength, "TERSE105", "methodNameLength", 3, PolicyAction.Warn,
                "name the method for what it does in the domain language"),
            new(PolicyRule.MeaninglessSuffix, "TERSE106", "meaninglessSuffix", 0, PolicyAction.Warn,
                "rename to state the responsibility instead of the suffix"),
            new(PolicyRule.Naming, "TERSE107", "naming", 0, PolicyAction.Warn,
                "rename to match the configured pattern for that declaration kind"),
            new(PolicyRule.AsyncVoid, "TERSE108", "asyncVoid", 0, PolicyAction.Warn,
                "return Task so the caller can await it and observe its exceptions"),
            new(PolicyRule.ComplexCondition, "TERSE109", "complexCondition", 3, PolicyAction.Warn,
                "name the condition - extract it into a predicate whose name says what it tests"),
            new(PolicyRule.ChainedReferences, "TERSE110", "chainedReferences", 3, PolicyAction.Off,
                "ask the collaborator for what you need instead of reaching through it"),
            new(PolicyRule.NestingDepth, "TERSE111", "nestingDepth", 3, PolicyAction.Warn,
                "invert the condition and return early, or extract the inner block"),
            new(PolicyRule.Comments, "TERSE112", "comments", 0, PolicyAction.Warn,
                "make the code say it - rename, extract a method, or split the type; /// XML doc comments are TERSE113 rather than this rule, and {\"policy\":{\"enabled\":false}} turns the whole policy, this rule included, off"),
            new(PolicyRule.XmlDocs, "TERSE113", "xmlDocs", 0, PolicyAction.Warn,
                "delete the /// block and let the signature say it; a public API that genuinely ships documentation sets {\"policy\":{\"rules\":{\"xmlDocs\":false}}}"),
            new(PolicyRule.CodeHealth, "TERSE114", "codeHealth", 9, PolicyAction.Warn,
                "raise the file's code health back to the threshold - unnest the deep blocks, split the complex or long methods, group the arguments into a parameter object and name the compound conditions; the measured line names each smell and the member carrying it"),
            new(PolicyRule.DuplicatedLiterals, "TERSE115", "duplicatedLiterals", 3, PolicyAction.Warn,
                "name the text once - a const the repeated uses all read; literals under 5 characters and attribute arguments are not counted"),
            new(PolicyRule.FieldsPerType, "TERSE116", "fieldsPerType", 15, PolicyAction.Warn,
                "group the fields that change together into a type of their own, or split the type; constants and static readonly fields are not counted"),
            new(PolicyRule.LocalsPerMethod, "TERSE117", "localsPerMethod", 15, PolicyAction.Warn,
                "extract a well-named helper that owns some of the locals, or gather the ones that travel together into a record"),
            new(PolicyRule.DelegateReturn, "TERSE118", "delegateReturn", 0, PolicyAction.Warn,
                "return the value itself and let the caller pass this method by name - SetTooltipSource(GetTooltip) over a string GetTooltip(), not a Func<string> built from lambdas"),
            new(PolicyRule.ConstantLambda, "TERSE119", "constantLambda", 0, PolicyAction.Warn,
                "pass the value, a flag or an enum instead of a lambda that only wraps it; where a mock setup needs () => 5, set \"constantLambda\": false for that folder under policy.overrides"),
            new(PolicyRule.LambdaLocal, "TERSE120", "lambdaLocal", 0, PolicyAction.Warn,
                "make it a private method and subscribe or pass that by name; a handler carrying per-call state is a method of a small named type"),
            new(PolicyRule.LocalFunctions, "TERSE121", "localFunctions", 0, PolicyAction.Warn,
                "make it a private method; what it captures becomes a parameter, a field or a small named type"),
            .. PolicyTopics.All,
        ];

    public const int CognitiveThreshold = 10;

    public static IReadOnlyList<string> MeaninglessSuffixes { get; } = ["Manager", "Processor", "Helper"];

    public static PolicyRuleInfo Of(PolicyRule rule) => (int)rule < All.Count ? All[(int)rule] : FromAnalyzer;

    private static PolicyRuleInfo FromAnalyzer { get; } =
        new(PolicyRule.Analyzer, "ANALYZER", "analyzers", 0, PolicyAction.Off, "follow the analyzer's message");

    public static PolicyRuleInfo? ByKey(string key) =>
        All.FirstOrDefault(info => string.Equals(info.Key, key, StringComparison.OrdinalIgnoreCase));

    public static string Keys() => string.Join(", ", All.Select(info => info.Key));
}
