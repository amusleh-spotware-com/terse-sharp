using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ImmutableDataRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. Declarations().Select(PackedApi.Kept),
        .. ReassignedParameters.Rules,
        .. ChangedArguments.Rules,
    ];

    private static ImmutableArray<CodeRule> Declarations() =>
    [
        .. DataClasses.Rules,
        .. SettableProperties.Rules,
        .. RecordFields.Rules,
        .. MutableStructs.Rules,
        .. StaticState.Rules,
        .. ExposedCollections.Rules,
    ];
}
