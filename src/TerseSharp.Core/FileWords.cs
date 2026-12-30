using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record FileWords(int[] Ids, VersionStamp Version)
{
    public bool HasCondition { get; init; }

    public bool HasExplicitName { get; init; }

    public bool IsOpaque { get; init; }

    public bool MayHold(WordSet wanted) => IsOpaque || wanted.Meets(Ids);

    public static FileWords From(ReadOnlySpan<char> text, WordTable table, VersionStamp version)
    {
        var reader = new WordReader(text);
        HashSet<int> seen = [];
        var hasExplicitName = false;

        while (reader.MoveNext())
        {
            seen.Add(table.Id(reader.Current));

            if (!reader.TryReadExplicitName(out var name))
                continue;

            hasExplicitName = true;
            seen.Add(table.Id(Joined(name)));
        }

        if (text.Contains('~'))
            seen.Add(table.Id(WellKnownMemberNames.DestructorName));

        int[] ids = [.. seen];
        Array.Sort(ids);

        return new(ids, version) { HasCondition = InactiveIndex.HasCondition(text), HasExplicitName = hasExplicitName, IsOpaque = reader.IsOpaque || CharacterReferences.HideALetter(text) };
    }

    private static ReadOnlySpan<char> Joined(ReadOnlySpan<char> name) =>
        name.IndexOfAnyWhiteSpace() < 0 ? name : string.Concat(name.ToString().Where(static character => !char.IsWhiteSpace(character)));
}
