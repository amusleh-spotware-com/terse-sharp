using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class SuspiciousCodeRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. MissingAsNull.Rules,
        .. LateNullChecks.Rules,
        .. SharedFields.Rules,
        .. ProcessOutput.Rules,
        .. NumberRanges.Rules,
        .. WrappedBounds.Rules,
        .. SameSides.Rules,
        .. CrossedMembers.Rules,
        .. RepeatedAxes.Rules,
        .. HashMembers.Rules,
        .. SwappedArguments.Rules,
        .. FormatTexts.Rules,
        .. LoggedTasks.Rules,
    ];
}
