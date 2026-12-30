using System.Buffers;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core.Impact;

internal readonly record struct TextWords(uint[] Hashes, bool Creates)
{
    private const string Creation = "new";

    public bool Names(ReadOnlySpan<uint> wanted)
    {
        foreach (var hash in wanted)
        {
            if (Hashes.AsSpan().BinarySearch(hash) >= 0)
                return true;
        }

        return false;
    }

    public static uint[] Hashed(IReadOnlyCollection<string> words)
    {
        var hashes = new uint[words.Count];
        var index = 0;

        foreach (var word in words)
            hashes[index++] = WordHash.Of(word);

        return hashes;
    }

    public static TextWords From(SourceText text)
    {
        var characters = ArrayPool<char>.Shared.Rent(text.Length);
        var hashes = ArrayPool<uint>.Shared.Rent((text.Length / 2) + 1);

        try
        {
            text.CopyTo(0, characters, 0, text.Length);

            return Read(characters.AsSpan(0, text.Length), hashes);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(characters);
            ArrayPool<uint>.Shared.Return(hashes);
        }
    }

    private static TextWords Read(ReadOnlySpan<char> text, Span<uint> hashes)
    {
        var reader = new WordReader(text);
        var creation = WordHash.Of(Creation);
        var creates = false;
        var count = 0;

        while (reader.Read(out var hash))
        {
            hashes[count++] = hash;
            creates |= hash == creation && reader.IsUntyped;
        }

        var found = hashes[..count];

        found.Sort();

        return new(found[..Distinct(found)].ToArray(), creates);
    }

    private static int Distinct(Span<uint> sorted)
    {
        var kept = 0;

        for (var index = 0; index < sorted.Length; index++)
        {
            if (index is 0 || sorted[index] != sorted[index - 1])
                sorted[kept++] = sorted[index];
        }

        return kept;
    }
}
