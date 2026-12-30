namespace TerseSharp.Core.Impact;

internal static class WordHash
{
    public const uint Seed = 2166136261;
    private const uint Prime = 16777619;

    public static uint Of(ReadOnlySpan<char> word)
    {
        var hash = Seed;

        foreach (var character in word)
            hash = Next(hash, character);

        return hash;
    }

    public static uint Next(uint hash, char character) => unchecked((hash ^ character) * Prime);
}
