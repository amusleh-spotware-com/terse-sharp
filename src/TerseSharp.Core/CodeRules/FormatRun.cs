namespace TerseSharp.Core.CodeRules;

internal readonly record struct FormatRun(string Text, int Start, int Length)
{
    public char Letter => Text[0];

    public int End => Start + Length;

    public FormatRun Lowered => this with { Text = Text.ToLowerInvariant() };

    public FormatRun Raised => this with { Text = Text.ToUpperInvariant() };
}
