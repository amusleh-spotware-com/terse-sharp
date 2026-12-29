using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeAndLocksRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [.. HttpClientPerCall.Rules, .. LostTimers.Rules, .. LockTargets.Rules, .. UnguardedAcquire.Rules, .. LockFields.Rules];
}
