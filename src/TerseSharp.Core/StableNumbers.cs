using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal readonly record struct NumberChange(NumberedMember Member, string Measured, string Fix);

internal static class StableNumbers
{
    public const string Attributes = "attributes";

    private static readonly ImmutableArray<string> Known = ["ProtoMember", "DataMember", "Key", "Id", "MemoryPackOrder"];

    public static async Task<PolicyFinding[]> FindingsAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, CancellationToken cancellationToken)
    {
        if (!PolicyScope.MayEnforce(options, PolicyRule.StableNumbers))
            return [];

        var found = new List<PolicyFinding>();

        foreach (var document in after.Documents())
        {
            if (before.Solution.GetDocument(document.Id) is { } held && await SourceAsync(held, cancellationToken).ConfigureAwait(false) is { } old && await SourceAsync(document, cancellationToken).ConfigureAwait(false) is { } current)
                found.AddRange(Findings(old, current, PositionFormat.Relative(after.Root, document.FilePath), options));
        }

        return [.. found];
    }

    public static IEnumerable<PolicyFinding> Findings(SyntaxNode before, SyntaxNode after, string path, PolicyOptions options) =>
        Findings(new NumberSource(before), new NumberSource(after), path, options);

    private static async Task<NumberSource?> SourceAsync(Document document, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return null;

        var source = new NumberSource(root);

        return source.IsComputed ? source with { Model = await document.ModelAsync(cancellationToken).ConfigureAwait(false) } : source;
    }

    private static IEnumerable<PolicyFinding> Findings(NumberSource before, NumberSource after, string path, PolicyOptions options)
    {
        var scope = PolicyScope.For(options, path);

        if (!scope.Options.Enforces(PolicyRule.StableNumbers))
            return [];

        var attributes = AttributesOf(scope.Options);
        var held = NumberedMembers.ReadFrom(before, attributes);

        return NumberedMembers.ReadFrom(after, attributes)
            .SelectMany(entry => held.TryGetValue(entry.Key, out var old) ? Changes(old, entry.Value) : [])
            .Select(change => Finding(change, path, scope));
    }

    private static FrozenSet<string> AttributesOf(PolicyOptions options) =>
        Known.Concat(options.Settings.TryGetValue(PolicyRuleSettings.Key(PolicyRules.Of(PolicyRule.StableNumbers), Attributes), out var added) ? added.Select(NumberTag.Stem) : []).ToFrozenSet(StringComparer.Ordinal);

    private static IEnumerable<NumberChange> Changes(NumberedType before, NumberedType after)
    {
        var moved = after.Members
            .Join(before.Members, static member => member.Name, static member => member.Name, static (member, old) => (Member: member, Old: old), StringComparer.Ordinal)
            .Where(static pair => pair.Member.HasMovedFrom(pair.Old))
            .ToArray();

        return after.IsEnum
            ? moved.Take(1).Select(first => Moved(first.Member, first.Old, moved.Length - 1))
            : moved.Select(static pair => Renumbered(pair.Member, pair.Old)).Concat(Reused(before, after));
    }

    private static IEnumerable<NumberChange> Reused(NumberedType before, NumberedType after)
    {
        var kept = after.Members.Select(static member => member.Name).ToHashSet(StringComparer.Ordinal);
        var known = before.Members.Select(static member => member.Name).ToHashSet(StringComparer.Ordinal);

        return after.Members
            .Where(member => !known.Contains(member.Name))
            .Join(before.Members.Where(member => !kept.Contains(member.Name)), static member => member.Number, static member => member.Number, static (member, old) => (Member: member, Old: old), StringComparer.Ordinal)
            .Where(static pair => !string.Equals(pair.Member.Type, pair.Old.Type, StringComparison.Ordinal))
            .Select(static pair => new NumberChange(
                pair.Member,
                "gives " + pair.Member.Name + " the number " + pair.Old.Number + ", which was " + pair.Old.Type + " " + pair.Old.Name,
                "leave " + pair.Old.Number + " unused and take the next free number, because saved data still holds a " + pair.Old.Type + " under it"));
    }

    private static NumberChange Renumbered(NumberedMember member, NumberedMember old) => new(
        member,
        "changes the number of " + member.Name + " from " + old.Number + " to " + member.Number,
        "keep " + old.Number + " on " + member.Name + ", because saved data and the other side of the wire know it by that number");

    private static NumberChange Moved(NumberedMember member, NumberedMember old, int others) => new(
        member,
        string.Create(CultureInfo.InvariantCulture, $"changes the value of {member.Name} from {old.Number} to {member.Number}{(others is 0 ? null : string.Create(CultureInfo.InvariantCulture, $" and {others} more behind it"))}"),
        "add a new enum member at the end, or give it an unused value of its own, so every value already saved keeps its meaning");

    private static PolicyFinding Finding(NumberChange change, string path, PolicyScope scope)
    {
        var position = change.Member.Node.GetLocation().GetLineSpan().StartLinePosition;

        return new(PolicyRule.StableNumbers, scope.Options.Limit(PolicyRule.StableNumbers).Action, path, position.Line + 1, position.Character + 1, DeclarationName.Of(change.Member.Node), change.Measured, "", "")
        {
            Fix = change.Fix,
            Override = scope.Match?.Label(PolicyRule.StableNumbers),
        };
    }
}
