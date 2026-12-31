using System.Xml;

namespace TerseSharp.Core;

public enum ResxEntryKind
{
    Text,
    Typed,
    Binary,
}

public sealed record ResxEntry(
    string Name,
    string Value,
    string? Comment,
    ResxEntryKind Kind,
    bool Preserved,
    int Line,
    int Start,
    int Length)
{
    public int End => Start + Length;

    public bool IsDesignerState => Name.StartsWith(">>", StringComparison.Ordinal) || Name.StartsWith('$');

    public bool IsTranslatable => Kind is ResxEntryKind.Text && !IsDesignerState;
}

public sealed class ResxDocument
{
    private ResxDocument(string path, string text, IReadOnlyList<ResxEntry> entries)
    {
        Path = path;
        Text = text;
        Entries = entries;
    }

    public string Path { get; }

    public string Text { get; }

    public IReadOnlyList<ResxEntry> Entries { get; }

    public string NewLine => Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    public bool IsSorted => Translatable
        .Zip(Translatable.Skip(1), static (entry, next) => string.CompareOrdinal(entry.Name, next.Name) <= 0)
        .All(static isOrdered => isOrdered);

    public IEnumerable<ResxEntry> Translatable => Entries.Where(entry => entry.IsTranslatable);

    public ResxEntry? Find(string name) =>
        Entries.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));

    public IReadOnlyList<ResxEntry> All(string name) =>
        [.. Entries.Where(entry => string.Equals(entry.Name, name, StringComparison.Ordinal))];

    public static Result<ResxDocument> Parse(string path, string text)
    {
        try
        {
            return Result.Ok(new ResxDocument(path, text, ResxReader.Read(text.AsMemory(), new TextPool())));
        }
        catch (XmlException exception)
        {
            return Result.Fail<ResxDocument>(Malformed(path, exception));
        }
    }

    internal static ResxDocument Held(string path, string text, ResxEntries entries) => new(path, text, entries.All);

    public static TerseError? FaultOf(string path, string text)
    {
        try
        {
            ResxReader.Check(text.AsMemory());

            return null;
        }
        catch (XmlException exception)
        {
            return Malformed(path, exception);
        }
    }

    private static TerseError Malformed(string path, XmlException exception) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'{path}' is not well-formed XML: {exception.Message}"),
        "repair the file before addressing its keys");

    public int InsertionPoint(string name)
    {
        var sorted = IsSorted
            ? Translatable.FirstOrDefault(entry => string.CompareOrdinal(entry.Name, name) > 0)
            : null;

        return sorted?.LineStart(Text) ?? EndOfEntries();
    }

    private int EndOfEntries()
    {
        var last = Entries.Count is 0 ? -1 : Entries[^1].End;
        var closing = Text.LastIndexOf("</root>", StringComparison.Ordinal);

        return last < 0 ? LineStartOf(Text, Math.Max(closing, 0)) : LineStartOf(Text, last) + LineLength(Text, last);
    }

    private static int LineLength(string text, int offset)
    {
        var end = text.IndexOf('\n', offset);

        return end < 0 ? text.Length - LineStartOf(text, offset) : end + 1 - LineStartOf(text, offset);
    }

    internal static int LineStartOf(string text, int offset) =>
        text.LastIndexOf('\n', Math.Max(Math.Min(offset, text.Length - 1), 0)) + 1;
}

public static class ResxEntryText
{
    public static int LineStart(this ResxEntry entry, string text) => ResxDocument.LineStartOf(text, entry.Start);
}
