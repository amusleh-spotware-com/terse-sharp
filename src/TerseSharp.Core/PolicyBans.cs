using System.Collections.Frozen;
using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record BannedApi(string Id, string? Message, PolicyAction Action)
{
    public string Origin { get; init; } = "bans.apis";
}

public readonly record struct BanFile(string Path, DateTime Written)
{
    public bool IsCurrent => File.GetLastWriteTimeUtc(Path) == Written;

    public static BanFile Stamped(string path) => new(path, File.GetLastWriteTimeUtc(path));
}

public sealed record PolicyBanList(
    ImmutableArray<BannedApi> Apis,
    FrozenDictionary<string, PolicyAction> Presets,
    FrozenDictionary<string, PolicyAction> Constructs)
{
    public static PolicyBanList None { get; } = new([], [], []);

    public string? File { get; init; }

    public bool IsRuled { get; init; }

    public ImmutableArray<BannedApi> Own { get; init; } = [];

    public ImmutableArray<BanFile> Files { get; init; } = [];

    public PolicyAction ApiAction => Strongest(Apis.Select(static entry => entry.Action).Concat(Presets.Values));

    public PolicyAction ConstructAction => Strongest(Constructs.Values);

    public static ImmutableArray<BannedApi> Merged(IEnumerable<BannedApi> entries)
    {
        var merged = new Dictionary<string, BannedApi>(StringComparer.Ordinal);

        foreach (var entry in entries)
            merged[entry.Id] = merged.TryGetValue(entry.Id, out var held) ? entry with { Message = entry.Message ?? held.Message } : entry;

        return [.. merged.Values];
    }

    private static PolicyAction Strongest(IEnumerable<PolicyAction> actions) => actions.Append(PolicyAction.Off).Max();
}
