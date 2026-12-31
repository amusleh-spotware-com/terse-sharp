using System.Xml;

namespace TerseSharp.Core;

internal sealed class ResxReader : IDisposable
{
    private const int NameBuffer = 256;
    private const int EntryDepth = 1;
    private const int FieldDepth = 2;
    private const string Closing = "</data>";
    private const string SelfClosing = "/>";

    private static readonly XmlReaderSettings Settings = new()
    {
        IgnoreWhitespace = true,
        DtdProcessing = DtdProcessing.Parse,
        MaxCharactersFromEntities = 10_000_000,
    };

    private readonly ReadOnlyMemory<char> text;
    private readonly TextPool pool;
    private readonly XmlReader reader;
    private readonly char[] buffer = new char[NameBuffer];

    private int line = 1;
    private int lineStart;

    private ResxReader(ReadOnlyMemory<char> text, TextPool pool)
    {
        this.text = text;
        this.pool = pool;
        reader = XmlReader.Create(new CharReader(text), Settings);
    }

    public static ResxEntry[] Read(ReadOnlyMemory<char> text, TextPool pool)
    {
        using var reader = new ResxReader(text, pool);

        return [.. reader.Entries()];
    }

    public static void Check(ReadOnlyMemory<char> text)
    {
        using var reader = XmlReader.Create(new CharReader(text), Settings);

        while (reader.Read())
        {
        }
    }

    public void Dispose() => reader.Dispose();

    private List<ResxEntry> Entries()
    {
        List<ResxEntry> entries = [];

        while (reader.Read())
        {
            if (reader is { NodeType: XmlNodeType.Element, Depth: EntryDepth, LocalName: "data" } && Entry() is { } entry)
                entries.Add(entry);
        }

        return entries;
    }

    private ResxEntry? Entry()
    {
        var number = ((IXmlLineInfo)reader).LineNumber;
        var column = ((IXmlLineInfo)reader).LinePosition;
        var marker = reader.IsEmptyElement ? SelfClosing : Closing;

        if (Name() is not { Length: > 0 } name)
            return null;

        var start = Math.Max(LineStart(number) + column - 2, 0);
        var length = LengthFrom(start, marker);
        var kind = Kind();
        var isPreserved = Has("xml:space");

        reader.MoveToElement();

        var (value, comment) = reader.IsEmptyElement ? (string.Empty, null) : Body();

        return length is 0 ? null : new(name, value, comment, kind, isPreserved, number, start, length);
    }

    private (string Value, string? Comment) Body()
    {
        string? value = null;
        string? comment = null;
        var whole = new ElementText();

        while (reader.Read() && reader.Depth > EntryDepth)
        {
            if (value is null && IsField("value"))
                value = Field();
            else if (comment is null && IsField("comment"))
                whole.Add(comment = pool.Shared(Field()));
            else if (value is null && HasText())
                whole.Add(reader.Value);
        }

        return (value ?? whole.ToString(), comment);
    }

    private bool IsField(string name) =>
        reader is { NodeType: XmlNodeType.Element, Depth: FieldDepth } && reader.LocalName.Equals(name, StringComparison.Ordinal);

    private string Field()
    {
        var held = new ElementText();

        if (reader.IsEmptyElement)
            return string.Empty;

        while (reader.Read() && reader.Depth > FieldDepth)
        {
            if (HasText())
                held.Add(reader.Value);
        }

        return held.ToString();
    }

    private bool HasText() =>
        reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace;

    private ResxEntryKind Kind()
    {
        if (Has("mimetype"))
            return ResxEntryKind.Binary;

        return Has("type") ? ResxEntryKind.Typed : ResxEntryKind.Text;
    }

    private bool Has(string attribute) => reader.MoveToAttribute(attribute);

    private string? Name()
    {
        if (!Has("name"))
            return null;

        var length = reader.ReadValueChunk(buffer, 0, buffer.Length);

        return length < buffer.Length - 1 ? pool.Shared(buffer.AsSpan(0, length)) : reader.GetAttribute("name");
    }

    private int LineStart(int number)
    {
        while (line < number && text.Span[lineStart..].IndexOf('\n') is var at and >= 0)
        {
            lineStart += at + 1;
            line++;
        }

        return lineStart;
    }

    private int LengthFrom(int start, string marker)
    {
        var found = text.Span[start..].IndexOf(marker, StringComparison.Ordinal);

        return found < 0 ? 0 : found + marker.Length;
    }
}
