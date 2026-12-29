using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct PlacedMember(MemberDeclarationSyntax Member, int Slot);

internal static class MemberOrderRule
{
    public const string Order = "order";

    public static ImmutableArray<CodeRule> Rules { get; } =
        [new(PolicyRule.MemberOrder, [SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration], Judge) { Syntactic = true }];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        var order = context.Settings(PolicyRule.MemberOrder, Order);

        if (order.IsEmpty || node is not TypeDeclarationSyntax { Members: [_, _, ..] members })
            return [];

        var slots = MemberSlots.From(order);
        var placed = Placed(members, slots);
        var kept = Kept(placed);

        return [.. Enumerable.Range(0, placed.Length).Where(index => !kept[index]).Select(index => Hit(placed, kept, index, slots))];
    }

    private static PlacedMember[] Placed(SyntaxList<MemberDeclarationSyntax> members, MemberSlots slots)
    {
        var placed = new List<PlacedMember>(members.Count);

        foreach (var member in members)
        {
            if (slots.SlotOf(member) is { } slot)
                placed.Add(new(member, slot));
        }

        return [.. placed];
    }

    private static bool[] Kept(PlacedMember[] placed)
    {
        var lengths = new int[placed.Length];
        var previous = new int[placed.Length];
        var last = -1;

        for (var index = 0; index < placed.Length; index++)
        {
            previous[index] = Longest(placed, lengths, index);
            lengths[index] = previous[index] < 0 ? 1 : lengths[previous[index]] + 1;
            last = last < 0 || lengths[index] > lengths[last] ? index : last;
        }

        return Chain(previous, last);
    }

    private static int Longest(PlacedMember[] placed, int[] lengths, int index)
    {
        var best = -1;

        for (var candidate = 0; candidate < index; candidate++)
        {
            if (placed[candidate].Slot <= placed[index].Slot && (best < 0 || lengths[candidate] > lengths[best]))
                best = candidate;
        }

        return best;
    }

    private static bool[] Chain(int[] previous, int last)
    {
        var kept = new bool[previous.Length];

        for (var index = last; index >= 0; index = previous[index])
            kept[index] = true;

        return kept;
    }

    private static RuleHit Hit(PlacedMember[] placed, bool[] kept, int index, MemberSlots slots)
    {
        var (member, slot) = placed[index];
        var above = LaterAbove(placed, kept, index);
        var name = NameOf(member);

        return above >= 0
            ? new(name + " stands below " + NameOf(placed[above].Member), "move " + name + " up: " + slots.Describe(slot) + " come before " + slots.Describe(placed[above].Slot)) { At = member, Shape = name }
            : new(name + " stands above members that come first", "move " + name + " down, behind the last of what comes before " + slots.Describe(slot)) { At = member, Shape = name };
    }

    private static int LaterAbove(PlacedMember[] placed, bool[] kept, int index)
    {
        var above = index - 1;

        while (above >= 0 && (!kept[above] || placed[above].Slot <= placed[index].Slot))
            above--;

        return above;
    }

    private static string NameOf(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        BaseFieldDeclarationSyntax { Declaration.Variables: [var variable, ..] } => variable.Identifier.ValueText,
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        ConstructorDeclarationSyntax => "the constructor",
        _ => RuleGuards.Shown(member),
    };
}
