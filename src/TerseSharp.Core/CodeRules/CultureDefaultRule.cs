using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class CultureDefaultRule
{
    public static ImmutableArray<CodeRule> Rules => [.. CultureTextCalls.Rules, .. CultureFolds.Rules, .. CultureSorts.Rules];
}
