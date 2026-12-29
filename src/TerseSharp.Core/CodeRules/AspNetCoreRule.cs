using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetCoreRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. AspNetResults.Rules,
        .. AspNetPayloads.Rules,
        .. AspNetClosedStreams.Rules,
        .. AspNetPipelineOrder.Rules,
        .. AspNetMiddleware.Rules,
        .. AspNetKeptScopes.Rules,
        .. AspNetDroppedWork.Rules,
        .. AspNetWorkers.Rules,
        .. AspNetRegistrations.Rules,
        .. AspNetOptions.Rules,
        .. AspNetAddresses.Rules,
        .. AspNetSections.Rules,
        .. AspNetOrigins.Rules,
        .. AspNetControllers.Rules,
        .. AspNetHubs.Rules,
        .. AspNetBinding.Rules,
        .. AspNetIdentities.Rules,
    ];
}
