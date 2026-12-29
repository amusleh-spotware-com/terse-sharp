using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum MemberKind
{
    Constants,
    StaticFields,
    Fields,
    Constructors,
    Properties,
    Events,
    Methods,
    NestedTypes,
    Tests,
}

internal enum PartRank
{
    Name,
    Attribute,
    Kind,
}

internal readonly record struct SlotPart(PartRank Rank, string Text)
{
    public static SlotPart? Parse(string text) => text switch
    {
        ['[', .. var name, ']'] => ConventionText.IsTypeName(name) ? new(PartRank.Attribute, NumberTag.Stem(name[(name.LastIndexOf('.') + 1)..])) : null,
        [>= 'a' and <= 'z', ..] => ConventionText.IsName(text) && Enum.TryParse<MemberKind>(text, ignoreCase: true, out _) ? new(PartRank.Kind, text) : null,
        _ => ConventionText.IsNameGlob(text) ? new(PartRank.Name, text) : null,
    };

    public bool Holds(MemberDeclarationSyntax member) => Rank switch
    {
        PartRank.Name => member is MethodDeclarationSyntax method && TypeFacts.IsLike(Text, method.Identifier.ValueText),
        PartRank.Attribute => Carries(member, Text),
        _ => KindOf(member) is { } kind && IsKind(kind),
    };

    public bool IsKind(MemberKind kind) => Rank is PartRank.Kind && string.Equals(kind.ToString(), Text, StringComparison.OrdinalIgnoreCase);

    private static bool Carries(MemberDeclarationSyntax member, string name) => member.AttributeLists
        .SelectMany(static list => list.Attributes)
        .Any(attribute => string.Equals(NumberTag.NameOf(attribute), name, StringComparison.Ordinal));

    private static MemberKind? KindOf(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field when field.Modifiers.Any(SyntaxKind.ConstKeyword) => MemberKind.Constants,
        FieldDeclarationSyntax field when field.Modifiers.Any(SyntaxKind.StaticKeyword) => MemberKind.StaticFields,
        FieldDeclarationSyntax => MemberKind.Fields,
        ConstructorDeclarationSyntax => MemberKind.Constructors,
        PropertyDeclarationSyntax or IndexerDeclarationSyntax => MemberKind.Properties,
        EventDeclarationSyntax or EventFieldDeclarationSyntax => MemberKind.Events,
        MethodDeclarationSyntax method => PolicyService.IsTest(method) ? MemberKind.Tests : MemberKind.Methods,
        BaseTypeDeclarationSyntax or DelegateDeclarationSyntax => MemberKind.NestedTypes,
        _ => null,
    };
}

internal sealed record MemberSlots(ImmutableArray<ImmutableArray<SlotPart>> Slots)
{
    private static readonly ImmutableArray<PartRank> Closest = [PartRank.Name, PartRank.Attribute, PartRank.Kind];

    public static MemberSlots From(ImmutableArray<string> order) => new([.. order.Select(Parts)]);

    public static bool IsReadable(string slot) => Split(slot) is [_, ..] parts && Array.TrueForAll(parts, static part => SlotPart.Parse(part) is not null);

    public string Describe(int slot) => string.Join(" or ", Slots[slot].Select(static part => part.Rank is PartRank.Attribute ? "[" + part.Text + "]" : part.Text));

    public int? SlotOf(MemberDeclarationSyntax member) => Closest
        .Select(rank => Find(part => part.Rank == rank && part.Holds(member)))
        .FirstOrDefault(static slot => slot is not null) ?? (member is MethodDeclarationSyntax ? Find(static part => part.IsKind(MemberKind.Methods)) : null);

    private static string[] Split(string slot) => slot.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static ImmutableArray<SlotPart> Parts(string slot) => [.. Split(slot).Select(SlotPart.Parse).OfType<SlotPart>()];

    private int? Find(Func<SlotPart, bool> holds)
    {
        for (var slot = 0; slot < Slots.Length; slot++)
        {
            if (Slots[slot].Any(holds))
                return slot;
        }

        return null;
    }
}
