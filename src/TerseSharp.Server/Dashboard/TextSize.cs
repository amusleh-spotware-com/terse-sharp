namespace TerseSharp.Server.Dashboard;

internal readonly record struct TextSize(long Characters, long Tokens)
{
    public static TextSize Unlimited { get; } = new(long.MaxValue, long.MaxValue);

    public static TextSize Of(ReadOnlySpan<char> text)
    {
        var scan = new TokenScan();

        scan.Read(text);

        return new(text.Length, scan.Tokens);
    }

    public static TextSize operator +(TextSize left, TextSize right) => new(left.Characters + right.Characters, left.Tokens + right.Tokens);

    public static TextSize operator -(TextSize left, TextSize right) => new(left.Characters - right.Characters, left.Tokens - right.Tokens);

    public TextSize AtMost(TextSize limit) => new(Math.Min(Characters, limit.Characters), Math.Min(Tokens, limit.Tokens));

    public TextSize Cut(long characters) => Characters <= characters ? this : new(characters, ((Tokens * characters) + (Characters / 2)) / Characters);
}
