using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class PolicyTopics
{
    public static IReadOnlyList<PolicyRuleInfo> All { get; } =
    [
        Topic(PolicyRule.StringEquality, "stringEquality", PolicyGroup.Strings, "compare with string.Equals and an explicit StringComparison") with { Settings = ["comparison"] },
        Topic(PolicyRule.CultureDefault, "cultureDefault", PolicyGroup.Strings, "pass the StringComparison, comparer or culture this call silently takes from the machine"),
        Topic(PolicyRule.BlockingWait, "blockingWait", PolicyGroup.Async, "await the task instead of blocking the thread on it"),
        Topic(PolicyRule.AsyncShape, "asyncShape", PolicyGroup.Async, "keep the task observable - return it, await it or store it"),
        Topic(PolicyRule.CancellationToken, "cancellationToken", PolicyGroup.Async, "pass on the token that is already in reach"),
        Optional(PolicyRule.AcceptToken, "acceptToken", PolicyGroup.Async, "take a CancellationToken as the last parameter"),
        Optional(PolicyRule.ExplicitNoToken, "explicitNoToken", PolicyGroup.Async, "pass the token in reach instead of CancellationToken.None"),
        Topic(PolicyRule.ExceptionShape, "exceptionShape", PolicyGroup.Exceptions, "keep the cause - filter, rethrow or pass the caught exception on"),
        Optional(PolicyRule.CatchAll, "catchAll", PolicyGroup.Exceptions, "catch the exceptions this block can handle, or add a when filter"),
        Topic(PolicyRule.ExceptionFlow, "exceptionFlow", PolicyGroup.Exceptions, "use the form that answers without throwing"),
        Topic(PolicyRule.LifetimeAndLocks, "lifetimeAndLocks", PolicyGroup.Lifetime, "share, keep or release the object for as long as it is needed"),
        Topic(PolicyRule.KeptAlive, "keptAlive", PolicyGroup.Lifetime, "end the registration where the object ends"),
        Topic(PolicyRule.Undisposed, "undisposed", PolicyGroup.Lifetime, "dispose it on every path, with using where it is local"),
        Topic(PolicyRule.EventLambda, "eventLambda", PolicyGroup.Lifetime, "subscribe and unsubscribe the same named method"),
        Topic(PolicyRule.IgnoredOrWrongValue, "ignoredOrWrongValue", PolicyGroup.Values, "use the value the call returns, computed in the type you need"),
        Topic(PolicyRule.SuspiciousCode, "suspiciousCode", PolicyGroup.Values, "check that this says what you meant"),
        Topic(PolicyRule.Suppressions, "suppressions", PolicyGroup.Values, "fix the finding, or justify the one suppression by name"),
        Optional(PolicyRule.NullForgiving, "nullForgiving", PolicyGroup.Values, "prove the value is not null with a pattern instead of asserting it"),
        Topic(PolicyRule.CalendarMath, "calendarMath", PolicyGroup.Dates, "let AddYears and AddMonths do the calendar"),
        Topic(PolicyRule.DateEqualityAndZones, "dateEqualityAndZones", PolicyGroup.Dates, "compare instants of one kind, in UTC"),
        Topic(PolicyRule.DateText, "dateText", PolicyGroup.Dates, "name the format, the culture and the style"),
        Topic(PolicyRule.BranchShape, "branchShape", PolicyGroup.PatternMatching, "write the choice as one switch expression or pattern"),
        Topic(PolicyRule.CopyToLook, "copyToLook", PolicyGroup.Performance, "look at the text through a span"),
        Topic(PolicyRule.ExtraCopy, "extraCopy", PolicyGroup.Performance, "build the value once, where it is needed"),
        Topic(PolicyRule.LinqWaste, "linqWaste", PolicyGroup.Performance, "use the operator that does the work in one pass"),
        Topic(PolicyRule.PerCallFactory, "perCallFactory", PolicyGroup.Performance, "build it once in a static readonly field"),
        Topic(PolicyRule.ModernApi, "modernApi", PolicyGroup.ModernApi, "use the member the framework now has for this"),
        Topic(PolicyRule.SecurityBasics, "securityBasics", PolicyGroup.Security, "use the safe form of this call"),
        Optional(PolicyRule.Inheritance, "inheritance", PolicyGroup.Types, "take the other class as a dependency or implement an interface") with { Settings = ["allowedBases"] },
        Topic(PolicyRule.SealedByDefault, "sealedByDefault", PolicyGroup.Types, "say who may derive from it - sealed unless you designed it for that") with { Settings = ["public", "openTypes"] },
        Topic(PolicyRule.ClosedByDefault, "closedByDefault", PolicyGroup.Types, "close the hierarchy so the compiler finds a missing case") with { Settings = ["openTypes"] },
        Topic(PolicyRule.ImmutableData, "immutableData", PolicyGroup.Functional, "make the data immutable and return a new value"),
        Topic(PolicyRule.FunctionalCore, "functionalCore", PolicyGroup.Functional, "pass the value in and return the result"),
        Topic(PolicyRule.ErrorsAsResults, "errorsAsResults", PolicyGroup.Functional, "return the failure as a value") with { Settings = ["resultTypes", "boundaryPaths"] },
        Topic(PolicyRule.FrameworkMisuse, "frameworkMisuse", PolicyGroup.Frameworks, "use the framework call the way its documentation asks"),
        Topic(PolicyRule.Blazor, "blazor", PolicyGroup.Frameworks, "use the component API the way the renderer expects"),
        Topic(PolicyRule.AspNetCore, "aspNetCore", PolicyGroup.Frameworks, "use the request pipeline the way it runs"),
        Topic(PolicyRule.EfCore, "efCore", PolicyGroup.Frameworks, "write the query and the model the provider can run"),
        Topic(PolicyRule.Unity, "unity", PolicyGroup.Frameworks, "follow the engine's object and frame rules"),
        Topic(PolicyRule.AotSafety, "aotSafety", PolicyGroup.Frameworks, "use the form that survives trimming and native AOT"),
        Topic(PolicyRule.SourceGenerator, "sourceGenerator", PolicyGroup.Generators, "keep the pipeline values small and comparable"),
        Topic(PolicyRule.BannedApis, "bannedApis", PolicyGroup.Bans, "use what the project names instead"),
        Topic(PolicyRule.BannedConstructs, "bannedConstructs", PolicyGroup.Bans, "write it without the construct this project forbids"),
        Topic(PolicyRule.Events, "events", PolicyGroup.Bans, "return a value, take a callback, or hand out an IDisposable subscription, IObservable<T>, Channel<T> or IAsyncEnumerable<T>"),
        Topic(PolicyRule.TestStrength, "testStrength", PolicyGroup.Frameworks, "write a test that can fail"),
        Topic(PolicyRule.LibraryMisuse, "libraryMisuse", PolicyGroup.Frameworks, "use the library call in the form that has an effect"),
        Topic(PolicyRule.WebSecurity, "webSecurity", PolicyGroup.Security, "check what comes from the request before it is used"),
        Topic(PolicyRule.ResourceLimits, "resourceLimits", PolicyGroup.Security, "keep a limit on what a caller can make the server read"),
        Topic(PolicyRule.UiCode, "uiCode", PolicyGroup.Frameworks, "follow the thread and property rules of the UI framework"),
        Topic(PolicyRule.XamlRules, "xamlRules", PolicyGroup.Frameworks, "write the markup the framework can load and show"),
        Topic(PolicyRule.BannedText, "bannedText", PolicyGroup.Bans, "write what the project asks for instead"),
        Topic(PolicyRule.ProtectedPaths, "protectedPaths", PolicyGroup.Bans, "leave the file alone, or change what it is made from"),
        Topic(PolicyRule.StableNumbers, "stableNumbers", PolicyGroup.Values, "keep every number that is already in use and give the new member the next free one") with { Settings = [StableNumbers.Attributes] },
        Convention(PolicyRule.PairedCalls, "pairedCalls", PairedCallsRule.Pairs, "write the closing call beside the opening one"),
        Convention(PolicyRule.BaseCalls, "baseCalls", BaseCallsRule.Methods, "call the base method from the override"),
        Convention(PolicyRule.TypeContracts, "typeContracts", TypeContractsRule.Require, "give the type what the project asks of its kind"),
        Convention(PolicyRule.MemberOrder, "memberOrder", MemberOrderRule.Order, "move the member to its place in the type"),
        Convention(PolicyRule.MemberSpacing, "memberSpacing", MemberSpacingRule.Compact, "put one blank line between the two members"),
    ];

    private static PolicyRuleInfo Topic(PolicyRule rule, string key, PolicyGroup group, string remedy) =>
        new(rule, IdOf(rule), key, 0, PolicyGroups.DefaultOf(group), remedy) { Group = group };

    private static PolicyRuleInfo Convention(PolicyRule rule, string key, string setting, string remedy) =>
        Topic(rule, key, PolicyGroup.Conventions, remedy) with { Settings = [setting, ConventionScope.Paths, ConventionScope.Except] };

    private static PolicyRuleInfo Optional(PolicyRule rule, string key, PolicyGroup group, string remedy) =>
        new(rule, IdOf(rule), key, 0, PolicyAction.Off, remedy) { Group = group, OptIn = true };

    private static string IdOf(PolicyRule rule) =>
        string.Create(CultureInfo.InvariantCulture, $"TERSE{100 + (int)rule}");
}
