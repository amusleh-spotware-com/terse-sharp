using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed class BanIndex
{
    private const string AttributeSuffix = "Attribute";

    private static readonly ConditionalWeakTable<PolicyBanList, BanIndex> Built = [];

    private static readonly FrozenDictionary<string, string> Keywords = new Dictionary<string, string>
    {
        ["bool"] = "T:System.Boolean",
        ["byte"] = "T:System.Byte",
        ["sbyte"] = "T:System.SByte",
        ["char"] = "T:System.Char",
        ["decimal"] = "T:System.Decimal",
        ["double"] = "T:System.Double",
        ["float"] = "T:System.Single",
        ["int"] = "T:System.Int32",
        ["uint"] = "T:System.UInt32",
        ["long"] = "T:System.Int64",
        ["ulong"] = "T:System.UInt64",
        ["short"] = "T:System.Int16",
        ["ushort"] = "T:System.UInt16",
        ["object"] = "T:System.Object",
        ["string"] = "T:System.String",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private readonly FrozenDictionary<string, ImmutableArray<BannedApi>> layers;

    private readonly FrozenSet<string> active;

    private readonly FrozenSet<string> names;

    private readonly ConcurrentDictionary<string, byte> verified = new(StringComparer.Ordinal);

    private BanIndex(PolicyBanList bans)
    {
        layers = PolicyBanList.Merged(Preset(bans).Concat(bans.Apis)).GroupBy(static entry => entry.Id, StringComparer.Ordinal).ToFrozenDictionary(static group => group.Key, static group => group.ToImmutableArray(), StringComparer.Ordinal);
        active = layers.Values.SelectMany(static held => held).Where(static entry => entry.Action is not PolicyAction.Off).Select(static entry => entry.Id).ToFrozenSet(StringComparer.Ordinal);
        names = active.SelectMany(NamesOf).ToFrozenSet(StringComparer.Ordinal);
        Listed = [.. bans.Apis.Where(static entry => entry.Action is not PolicyAction.Off)];
        Obsolete = bans.Presets.GetValueOrDefault(PolicyBanPresets.Obsolete);
        HasNamespaces = active.Any(static id => id.StartsWith("N:", StringComparison.Ordinal));
        HasConstructors = active.Any(static id => id.Contains(BanIds.Constructor, StringComparison.Ordinal));
        HasIndexers = active.Any(static id => id.StartsWith("P:", StringComparison.Ordinal) && id.EndsWith(')'));
        HasSetters = active.Any(BanIds.IsSetter);
    }

    public ImmutableArray<BannedApi> Listed { get; }

    public PolicyAction Obsolete { get; }

    public bool HasNamespaces { get; }

    private bool HasConstructors { get; }

    private bool HasIndexers { get; }

    private bool MarksObsolete => Obsolete is not PolicyAction.Off;

    public bool HasSetters { get; }

    public bool IsDue(string path) => Listed.Any(entry => IsDue(entry, path));

    public BannedApi[] Claimed(string path) => [.. Listed.Where(entry => IsDue(entry, path) && verified.TryAdd(entry.Id, 0))];

    private bool IsDue(BannedApi entry, string path) => !verified.ContainsKey(entry.Id) && entry.Scope.Covers(path);

    public static BanIndex For(RuleContext context) => Built.GetValue(context.Options.Bans, static bans => new BanIndex(bans));

    public bool MayName(string identifier) => HasNamespaces || MarksObsolete || names.Contains(identifier);

    public bool MayHold(SyntaxNode node) => node switch
    {
        ObjectCreationExpressionSyntax => HasConstructors || MarksObsolete,
        ImplicitObjectCreationExpressionSyntax => names.Count > 0 || MarksObsolete,
        ElementAccessExpressionSyntax => HasIndexers,
        PredefinedTypeSyntax type => Keywords.TryGetValue(type.Keyword.ValueText, out var id) && active.Contains(id),
        _ => false,
    };

    public BannedApi? Find(string id, string path) =>
        layers.TryGetValue(id, out var held) ? held.LastOrDefault(entry => entry.Scope.Covers(path)) : null;

    public BannedApi? Find(ISymbol symbol, string path)
    {
        var definition = ((symbol as IMethodSymbol)?.ReducedFrom ?? symbol).OriginalDefinition;

        return definition.GetDocumentationCommentId() is { } id ? Find(id, path) ?? Find(BanIds.AllOverloads(id), path) : null;
    }

    private static IEnumerable<BannedApi> Preset(PolicyBanList bans) => bans.Presets
        .Where(static preset => preset.Value is not PolicyAction.Off)
        .OrderBy(static preset => preset.Value)
        .SelectMany(static preset => PolicyBanPresets.Entries(preset.Key).Select(entry => entry with { Action = preset.Value }));

    private static string[] NamesOf(string id) => BanIds.SimpleName(id) switch
    {
        { Length: > 9 } name when name.EndsWith(AttributeSuffix, StringComparison.Ordinal) => [name, name[..^AttributeSuffix.Length]],
        var name => [name],
    };
}
