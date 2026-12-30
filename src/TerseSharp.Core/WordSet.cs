namespace TerseSharp.Core;

internal sealed class WordSet(int[] ids, int known)
{
    private const int Few = 4;
    private const int BitsShift = 6;
    private readonly ulong[] bits = ids.Length > Few ? Bits(ids, known) : [];

    public static readonly WordSet Empty = new([], 0);

    public bool IsEmpty => ids is [];

    public ReadOnlySpan<int> Ids => ids;

    public int Known => known;

    public bool Knows(int id) => id < known;

    public bool Contains(int id) => bits is [] ? Array.IndexOf(ids, id) >= 0 : (uint)(id >> BitsShift) < (uint)bits.Length && (bits[id >> BitsShift] & (1UL << id)) is not 0;

    public bool Meets(int[] sorted) => bits is [] ? HoldsOne(sorted) : MarksOne(sorted);

    public bool All(int[] sorted)
    {
        foreach (var id in ids)
        {
            if (sorted.AsSpan().BinarySearch(id) < 0)
                return false;
        }

        return true;
    }

    private bool HoldsOne(int[] sorted)
    {
        foreach (var id in ids)
        {
            if (sorted.AsSpan().BinarySearch(id) >= 0)
                return true;
        }

        return false;
    }

    private bool MarksOne(int[] sorted)
    {
        foreach (var id in sorted)
        {
            if (Contains(id))
                return true;
        }

        return false;
    }

    private static ulong[] Bits(int[] ids, int known)
    {
        var marked = new ulong[(known >> BitsShift) + 1];

        foreach (var id in ids)
            marked[id >> BitsShift] |= 1UL << id;

        return marked;
    }
}
