using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ConventionRules
{
    private static readonly ImmutableArray<CodeRule> Everywhere =
    [
        .. PairedCallsRule.Rules,
        .. BaseCallsRule.Rules,
        .. TypeContractsRule.Rules,
        .. MemberOrderRule.Rules,
        .. MemberSpacingRule.Rules,
    ];

    public static ImmutableArray<CodeRule> Rules { get; } = [.. Everywhere.Select(ConventionScope.Limited)];
}
