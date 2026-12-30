using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TerseSharp.Core;

internal readonly struct SketchCanvas(ulong[] scratch, int words) : IDisposable
{
    private const int WordBits = 64;
    private const int MinBits = 512;
    private const int MaxBits = 1 << Trigram.HashBits;
    private const int BitsPerByte = 4;
    private const int BitsPerTrigram = 2;

    private Span<ulong> Drawn => scratch.AsSpan(0, words);

    public static SketchCanvas For(long length)
    {
        var bits = Math.Clamp((int)BitOperations.RoundUpToPowerOf2((uint)Math.Min(length, MaxBits) * BitsPerByte), MinBits, MaxBits);
        var canvas = new SketchCanvas(ArrayPool<ulong>.Shared.Rent(bits / WordBits), bits / WordBits);

        canvas.Drawn.Clear();

        return canvas;
    }

    public void Mark(ReadOnlySpan<byte> content) => Trigram.Mark(content, Drawn);

    public ulong[] Finished()
    {
        var kept = Drawn;
        var wanted = Math.Max(Marked(kept) * BitsPerTrigram, MinBits);

        while (kept.Length * WordBits / 2 >= wanted)
        {
            var half = kept[..(kept.Length / 2)];

            Merge(half, kept[half.Length..]);
            kept = half;
        }

        return kept.ToArray();
    }

    public void Dispose() => ArrayPool<ulong>.Shared.Return(scratch);

    private static int Marked(ReadOnlySpan<ulong> words)
    {
        var marked = 0;

        foreach (var word in words)
            marked += BitOperations.PopCount(word);

        return marked;
    }

    private static void Merge(Span<ulong> target, ReadOnlySpan<ulong> other)
    {
        var wide = MemoryMarshal.Cast<ulong, Vector<ulong>>(target);
        var source = MemoryMarshal.Cast<ulong, Vector<ulong>>(other);

        for (var index = 0; index < wide.Length; index++)
            wide[index] |= source[index];

        for (var index = wide.Length * Vector<ulong>.Count; index < target.Length; index++)
            target[index] |= other[index];
    }
}
