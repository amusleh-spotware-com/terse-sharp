using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ImmutableDataRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. DataClasses.Rules,
        .. SettableProperties.Rules,
        .. RecordFields.Rules,
        .. MutableStructs.Rules,
        .. StaticState.Rules,
        .. ExposedCollections.Rules,
        .. ReassignedParameters.Rules,
        .. ChangedArguments.Rules,
    ];
}
