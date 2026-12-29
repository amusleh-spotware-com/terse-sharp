using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ModernApiRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. OuterJoins.Rules,
        .. ModernSequences.Rules,
        .. RegexLoops.Rules,
        .. ReplacedMembers.Rules,
        .. ThrowGuards.Rules,
        .. SpanParameters.Rules,
        .. BackingFields.Rules,
        .. ExtensionMethodForms.Rules,
    ];
}
