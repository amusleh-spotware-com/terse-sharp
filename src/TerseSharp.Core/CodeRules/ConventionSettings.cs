using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ConventionSettings
{
    public static bool AreReadable(PolicyRule rule, string name, ImmutableArray<string> values) => (rule, name) switch
    {
        (_, ConventionScope.Paths or ConventionScope.Except) => values.All(PolicyOverride.IsUsablePath),
        (PolicyRule.PairedCalls, _) => values.All(static value => CallPair.Parse(value) is not null),
        (PolicyRule.TypeContracts, _) => values.All(static value => TypeContractText.Parse(value) is not null),
        (PolicyRule.MemberOrder, _) => values.All(MemberSlots.IsReadable),
        (PolicyRule.BaseCalls or PolicyRule.StableNumbers or PolicyRule.MemberSpacing, _) => values.All(static value => ConventionText.IsName(value)),
        _ => true,
    };
}
