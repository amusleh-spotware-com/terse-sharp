using System.Collections.Immutable;
using System.Text;

namespace TerseSharp.Core;

internal static class Trigram
{
    public const int HashBits = 18;

    public const int Width = 3;
    private const int WordShift = 6;
    private const uint Window = 0xFFFFFF;
    private const ulong Mix = 0x9E3779B97F4A7C15;
    private const int MixShift = 40;

    public static void Mark(ReadOnlySpan<byte> content, Span<ulong> words)
    {
        var mask = (uint)((words.Length << WordShift) - 1);
        var window = 0u;
        var seen = 0;

        foreach (var value in content)
        {
            window = Next(window, value);
            seen++;

            if (seen < Width)
                continue;

            var bit = Hash(window) & mask;

            words[(int)(bit >> WordShift)] |= 1UL << (int)bit;
        }
    }

    public static int[] Of(ImmutableArray<string> literals)
    {
        HashSet<int> hashes = [];

        foreach (var literal in literals)
            hashes.UnionWith(Of(literal));

        return [.. hashes];
    }

    private static int[] Of(string literal)
    {
        var bytes = Encoding.UTF8.GetBytes(literal);
        var hashes = new int[Math.Max(bytes.Length - Width + 1, 0)];
        var window = 0u;

        for (var index = 0; index < bytes.Length; index++)
        {
            window = Next(window, bytes[index]);

            if (index + 1 >= Width)
                hashes[index + 1 - Width] = (int)Hash(window);
        }

        return hashes;
    }

    private static uint Next(uint window, byte value) => ((window << 8) | Folded(value)) & Window;

    private static uint Folded(byte value) => (uint)(value - 'A') <= 'Z' - 'A' ? value | 0x20u : value;

    private static uint Hash(uint window) => (uint)((window * Mix) >> MixShift) & ((1u << HashBits) - 1);
}
