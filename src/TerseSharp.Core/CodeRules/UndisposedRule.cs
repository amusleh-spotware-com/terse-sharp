using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [.. UndisposedLocals.Rules, .. UndisposedFields.Rules, .. UndisposedReplacements.Rules, .. UndisposedTeardown.Rules, .. UndisposedMemory.Rules, .. UndisposedHandovers.Rules];
}
