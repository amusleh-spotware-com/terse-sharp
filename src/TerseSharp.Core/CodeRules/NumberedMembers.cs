using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct NumberedMember(string Name, string Number, string Type, SyntaxNode Node)
{
    public string Origin { get; init; } = string.Empty;

    public bool HasMovedFrom(NumberedMember old) =>
        string.Equals(Origin, old.Origin, StringComparison.Ordinal) && !string.Equals(Number, old.Number, StringComparison.Ordinal);
}

internal sealed record NumberedType(bool IsEnum, NumberedMember[] Members);

internal sealed record NumberSource(SyntaxNode Root, SemanticModel? Model = null)
{
    public bool IsComputed => Model is null && Root.DescendantNodes(static within => within is not BlockSyntax)
        .OfType<EnumMemberDeclarationSyntax>()
        .Any(static member => member.EqualsValue is { Value: var written } && NumberTag.Parse(written) is null);

    public string? ConstantOf(EnumMemberDeclarationSyntax member) =>
        Model?.GetDeclaredSymbol(member) is { HasConstantValue: true, ConstantValue: IFormattable value } ? value.ToString(null, CultureInfo.InvariantCulture) : null;
}

internal static class NumberedMembers
{
    public static Dictionary<string, NumberedType> ReadFrom(NumberSource source, IReadOnlySet<string> attributes) => source.Root
        .DescendantNodes(static within => within is not BlockSyntax)
        .OfType<BaseTypeDeclarationSyntax>()
        .Select(type => KeyValuePair.Create(FullName(type), new NumberedType(type is EnumDeclarationSyntax, MembersOf(type, source, attributes))))
        .Where(static entry => entry.Value.Members is [_, ..])
        .GroupBy(static entry => entry.Key, static entry => entry.Value, StringComparer.Ordinal)
        .ToDictionary(static group => group.Key, static group => new NumberedType(group.First().IsEnum, [.. group.SelectMany(static part => part.Members)]), StringComparer.Ordinal);

    private static string FullName(BaseTypeDeclarationSyntax type) => string.Join('.', type.AncestorsAndSelf().Select(NameOf).OfType<string>().Reverse());

    private static string? NameOf(SyntaxNode node) => node switch
    {
        TypeDeclarationSyntax type => type.Identifier.ValueText + type.TypeParameterList,
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
        _ => null,
    };

    private static NumberedMember[] MembersOf(BaseTypeDeclarationSyntax type, NumberSource source, IReadOnlySet<string> attributes) => type switch
    {
        EnumDeclarationSyntax { Members: var members } when IsPublic(type) => Values(members, source),
        TypeDeclarationSyntax { Members: var members, ParameterList: var parameters } =>
        [
            .. (parameters?.Parameters ?? []).Select(parameter => NumberTag.ReadFrom(parameter, attributes)).OfType<NumberedMember>(),
            .. members.Select(member => NumberTag.ReadFrom(member, attributes)).OfType<NumberedMember>(),
        ],
        _ => [],
    };

    private static bool IsPublic(SyntaxNode type) => type.AncestorsAndSelf()
        .OfType<BaseTypeDeclarationSyntax>()
        .All(static declared => declared.Modifiers.Any(SyntaxKind.PublicKeyword));

    private static NumberedMember[] Values(SeparatedSyntaxList<EnumMemberDeclarationSyntax> members, NumberSource source)
    {
        var values = new NumberedMember[members.Count];
        var origin = string.Empty;
        var next = 0L;

        for (var index = 0; index < values.Length; index++)
        {
            if (members[index].EqualsValue is { Value: var written })
                (origin, next) = NumberTag.Parse(written) is { } number ? (string.Empty, number) : (ConventionText.Plain(written), 0L);

            values[index] = Valued(members[index], source.ConstantOf(members[index]), origin, next++);
        }

        return values;
    }

    private static NumberedMember Valued(EnumMemberDeclarationSyntax member, string? constant, string origin, long offset) => constant is { } known
        ? new(member.Identifier.ValueText, known, string.Empty, member)
        : new(member.Identifier.ValueText, Written(origin, offset), string.Empty, member) { Origin = origin };

    private static string Written(string origin, long offset) => (origin.Length, offset) switch
    {
        (0, _) => offset.ToString(CultureInfo.InvariantCulture),
        (_, 0) => origin,
        _ => string.Create(CultureInfo.InvariantCulture, $"{origin}+{offset}"),
    };
}
