using System.Collections.Concurrent;

namespace TerseSharp.Core.CodeRules;

internal static class TypeContractText
{
    private const string Arrow = "=>";

    private const string AnyName = "*";

    private const string Within = " in ";

    private static readonly ConcurrentDictionary<string, TypeContract?> Read = new(StringComparer.Ordinal);

    public static TypeContract? Parse(string text) => Read.GetOrAdd(text, static asked => Scoped(asked));

    private static TypeContract? Scoped(string text)
    {
        var place = text.LastIndexOf(Within, StringComparison.Ordinal);

        if (place < 0)
            return Unscoped(text);

        var paths = text[(place + Within.Length)..].Split(',', StringSplitOptions.TrimEntries);

        return Array.TrueForAll(paths, PolicyOverride.IsUsablePath) && Unscoped(text.AsSpan(0, place)) is { } contract
            ? contract with { Scope = new([.. paths], []) }
            : null;
    }

    private static TypeContract? Unscoped(ReadOnlySpan<char> text)
    {
        var arrow = text.IndexOf(Arrow, StringComparison.Ordinal);

        if (arrow < 0)
            return null;

        var subject = text[..arrow];
        var demand = text[(arrow + Arrow.Length)..].Trim();
        var colon = subject.IndexOf(':');

        return colon < 0 ? Named(subject.Trim(), null, demand) : Based(subject[..colon].Trim(), subject[(colon + 1)..].Trim(), demand);
    }

    private static TypeContract? Based(ReadOnlySpan<char> subject, ReadOnlySpan<char> held, ReadOnlySpan<char> demand) =>
        ConventionText.IsTypeName(held) ? Named(subject, held.ToString(), demand) : null;

    private static TypeContract? Named(ReadOnlySpan<char> subject, string? held, ReadOnlySpan<char> demand)
    {
        var space = subject.IndexOf(' ');
        var name = space < 0 ? AnyName : subject[(space + 1)..].Trim();

        var attribute = demand is ['[', .. var inner, ']'] ? inner : [];
        var asked = attribute.IsEmpty ? demand : attribute;

        if (!ConventionText.IsTypeName(asked) || !ConventionText.IsNameGlob(name) || KindOf(space < 0 ? subject : subject[..space]) is not { } kind)
            return null;

        return kind is ContractKind.Enum or ContractKind.EnumMember && (attribute.IsEmpty || held is not null)
            ? null
            : new(kind, name.ToString(), held, asked.ToString()) { DemandsAttribute = !attribute.IsEmpty };
    }

    private static ContractKind? KindOf(ReadOnlySpan<char> word) => word switch
    {
        "type" => ContractKind.Type,
        "class" => ContractKind.Class,
        "struct" => ContractKind.Struct,
        "interface" => ContractKind.Interface,
        "enum" => ContractKind.Enum,
        "enumMember" => ContractKind.EnumMember,
        _ => null,
    };
}
