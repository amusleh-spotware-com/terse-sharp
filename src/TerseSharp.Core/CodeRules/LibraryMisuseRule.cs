using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class LibraryMisuseRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. PollyBreakers.Rules,
        .. PollyDelegates.Rules,
        .. ValidatorAsyncRules.Rules,
        .. ValidatorConditions.Rules,
        .. GrainThreads.Rules,
        .. LibraryLogScopes.Rules,
        .. LibraryChannels.Rules,
    ];
}
