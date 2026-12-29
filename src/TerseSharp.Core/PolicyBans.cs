using System.Collections.Frozen;
using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record BannedApi(string Id, string? Message, PolicyAction Action)
{
    public string Origin { get; init; } = "bans.apis";

    public BanScope Scope { get; init; } = BanScope.Everywhere;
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

    public ImmutableArray<BannedApi> Texts { get; init; } = [];

    public ImmutableArray<BannedApi> Paths { get; init; } = [];

    public PolicyAction TextAction => Strongest(Texts.Select(static entry => entry.Action));

    public PolicyAction PathAction => Strongest(Paths.Select(static entry => entry.Action));

    public PolicyAction ApiAction => Strongest(Apis.Select(static entry => entry.Action).Concat(Presets.Values));

    public PolicyAction ConstructAction => Strongest(Constructs.Values);

    public static ImmutableArray<BannedApi> Merged(IEnumerable<BannedApi> entries) =>
        [.. entries.GroupBy(static entry => entry.Id, StringComparer.Ordinal).SelectMany(Layered)];

    private static List<BannedApi> Layered(IEnumerable<BannedApi> declared)
    {
        List<BannedApi> layers = [];
        string? message = null;

        foreach (var entry in declared)
        {
            message = entry.Message ?? message;
            layers.RemoveAll(held => entry.Scope.IsEverywhere || held.Scope == entry.Scope);
            layers.Add(entry with { Message = message });
        }

        return layers;
    }

    private static PolicyAction Strongest(IEnumerable<PolicyAction> actions) => actions.Append(PolicyAction.Off).Max();
}
