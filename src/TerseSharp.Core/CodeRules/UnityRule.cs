using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class UnityRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. UnityConstruction.Rules,
        .. UnityNullTests.Rules,
        .. UnityThreads.Rules,
        .. UnityAwaitables.Rules,
        .. UnityFields.Rules,
        .. UnityCalls.Rules,
        .. UnityJobs.Rules,
        .. UnityMessages.Rules,
        .. UnityFrameCosts.Rules,
        .. UnityFrameQueries.Rules,
        .. UnityFrameTexts.Rules,
        .. UnityBodies.Rules,
        .. UnityEditorUsings.Rules,
    ];
}
