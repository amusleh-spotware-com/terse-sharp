namespace TerseSharp.Core;

public readonly record struct MarkupRevision(string Full, string Before, string After)
{
    public MarkupRevision Reversed => this with { Before = After, After = Before };
}
