using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

public sealed record BannedApi(string Id, string? Message, PolicyAction Action);

public sealed record PolicyBanList(
    ImmutableArray<BannedApi> Apis,
    FrozenDictionary<string, PolicyAction> Presets,
    FrozenDictionary<string, PolicyAction> Constructs)
{
    public static PolicyBanList None { get; } = new([], [], []);

    public string? File { get; init; }
}

internal static class PolicyBanSettings
{
    public static PolicyOptions With(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy["bans"] is not null and not JsonObject)
            ignored.Add("bans");

        return options;
    }
}
