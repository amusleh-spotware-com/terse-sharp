using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class KeptAliveRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [.. KeptEvents.Rules, .. KeptRegistrations.Rules, .. KeptTimers.Rules, .. KeptCreations.Rules, .. KeptStatics.Rules, .. KeptServices.Rules];
}
