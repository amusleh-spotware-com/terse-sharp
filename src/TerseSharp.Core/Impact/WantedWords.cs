namespace TerseSharp.Core.Impact;

internal readonly record struct WantedWords(uint[] Hashes, bool Creations)
{
    public bool Wants(TextWords words) => words.Names(Hashes) || (Creations && words.Creates);
}
