namespace TerseSharp.Core;

internal sealed class ContentSketch(FileProof proof, int version, ulong[] words)
{
    private const int WordBits = 64;
    private const int WordShift = 6;

    private object? holder;
    private int composed = -1;

    public FileProof Proof { get; } = proof;

    public bool IsHeldBy(object? watch) => watch is not null && ReferenceEquals(Volatile.Read(ref holder), watch);

    public void Held(object by) => Volatile.Write(ref holder, by);

    public int Version { get; } = version;

    public bool IsBlank => words is [];

    public int? Composed => Volatile.Read(ref composed) is var counted and >= 0 ? counted : null;

    public void Counted(int lookups) => Volatile.Write(ref composed, lookups);

    public int Bytes => words.Length * sizeof(ulong);

    public bool MayHold(ReadOnlySpan<int> trigrams)
    {
        if (words is [])
            return false;

        var mask = (words.Length * WordBits) - 1;

        foreach (var trigram in trigrams)
        {
            var bit = trigram & mask;

            if ((words[bit >> WordShift] >> bit & 1) is 0)
                return false;
        }

        return true;
    }
}
