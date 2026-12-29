using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class CodeRuleCatalog
{
    public static ImmutableArray<CodeRule> All { get; } =
    [
        .. StringEqualityRule.Rules,
        .. CultureDefaultRule.Rules,
        .. BlockingWaitRule.Rules,
        .. AsyncShapeRule.Rules,
        .. CancellationTokenRules.Rules,
        .. ExceptionShapeRules.Rules,
        .. ExceptionFlowRule.Rules,
        .. LifetimeAndLocksRule.Rules,
        .. KeptAliveRule.Rules,
        .. UndisposedRule.Rules,
        .. EventRules.Rules,
        .. IgnoredOrWrongValueRule.Rules,
        .. SuspiciousCodeRule.Rules,
        .. SuppressionRules.Rules,
        .. CalendarMathRule.Rules,
        .. DateEqualityRule.Rules,
        .. DateTextRule.Rules,
        .. BranchShapeRule.Rules,
        .. CopyToLookRule.Rules,
        .. ExtraCopyRule.Rules,
        .. LinqWasteRule.Rules,
        .. PerCallFactoryRule.Rules,
        .. ModernApiRule.Rules,
        .. SecurityBasicsRule.Rules,
        .. InheritanceRule.Rules,
        .. SealedByDefaultRule.Rules,
        .. ClosedByDefaultRule.Rules,
        .. ImmutableDataRule.Rules,
        .. FunctionalCoreRule.Rules,
        .. ErrorsAsResultsRule.Rules,
        .. FrameworkMisuseRule.Rules,
        .. BlazorRule.Rules,
        .. AspNetCoreRule.Rules,
        .. EfCoreRule.Rules,
        .. UnityRule.Rules,
        .. AotSafetyRule.Rules,
        .. SourceGeneratorRule.Rules,
        .. BannedApisRule.Rules,
        .. BannedConstructsRule.Rules,
        .. TestStrengthRule.Rules,
        .. LibraryMisuseRule.Rules,
        .. WebSecurityRule.Rules,
        .. ResourceLimitsRule.Rules,
        .. UiCodeRule.Rules,
    ];
}
