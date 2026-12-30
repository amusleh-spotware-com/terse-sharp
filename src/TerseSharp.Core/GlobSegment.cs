namespace TerseSharp.Core;

internal readonly record struct GlobSegment(string Prefix, string[] Inner, string Suffix, bool Open)
{
    public static readonly GlobSegment AnyName = new(string.Empty, [], string.Empty, Open: true);

    public static readonly GlobSegment AnyFolders = new(string.Empty, [], string.Empty, Open: true) { Spans = true };

    public bool Spans { get; private init; }

    public static GlobSegment Of(ReadOnlySpan<char> text)
    {
        var first = text.IndexOf('*');

        if (first < 0)
            return new(new string(text), [], string.Empty, Open: false);

        var last = text.LastIndexOf('*');

        return new(new string(text[..first]), Pieces(text[first..last]), new string(text[(last + 1)..]), Open: true);
    }

    public bool Matches(ReadOnlySpan<char> name)
    {
        if (!Open)
            return name.Equals(Prefix, StringComparison.OrdinalIgnoreCase);

        return name.Length >= Prefix.Length + Suffix.Length
            && name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
            && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            && Holds(name[Prefix.Length..^Suffix.Length]);
    }

    private bool Holds(ReadOnlySpan<char> name)
    {
        var rest = name;

        foreach (var piece in Inner)
        {
            var at = rest.IndexOf(piece, StringComparison.OrdinalIgnoreCase);

            if (at < 0)
                return false;

            rest = rest[(at + piece.Length)..];
        }

        return true;
    }

    private static string[] Pieces(ReadOnlySpan<char> text)
    {
        List<string> pieces = [];

        foreach (var range in text.Split('*'))
        {
            if (text[range] is { IsEmpty: false } piece)
                pieces.Add(new string(piece));
        }

        return [.. pieces];
    }
}
