using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class AotSafetyRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. AotSuppressions.Rules,
        .. AotReflection.Rules,
        .. AotDynamics.Rules,
        .. AotMembers.Rules,
        .. AotJson.Rules,
        .. AotPackages.Rules,
    ];
}
