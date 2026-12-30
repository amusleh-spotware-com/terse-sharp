namespace TerseSharp.Core;

internal sealed class ContentSketch(FileProof proof, int version, ulong[] words)
{
    private const int WordBits = 64;
    private const int WordShift = 6;

    public FileProof Proof { get; } = proof;

    public int Version { get; } = version;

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
