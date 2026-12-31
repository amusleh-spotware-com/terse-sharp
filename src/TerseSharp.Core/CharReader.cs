namespace TerseSharp.Core;

internal sealed class CharReader(ReadOnlyMemory<char> text) : TextReader
{
    private ReadOnlyMemory<char> rest = text;

    public override int Peek() => rest.IsEmpty ? -1 : rest.Span[0];

    public override int Read()
    {
        var next = Peek();

        rest = rest[Math.Min(1, rest.Length)..];

        return next;
    }

    public override int Read(char[] buffer, int index, int count) => Read(buffer.AsSpan(index, count));

    public override int Read(Span<char> buffer)
    {
        var taken = Math.Min(buffer.Length, rest.Length);

        rest.Span[..taken].CopyTo(buffer);
        rest = rest[taken..];

        return taken;
    }
}
