using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class TestStrengthRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. AssertAwaits.Rules,
        .. AssertDrops.Rules,
        .. AssertSwallows.Rules,
        .. AssertTautologies.Rules,
        .. AssertMocks.Rules,
        .. TestChecks.Rules,
    ];
}
