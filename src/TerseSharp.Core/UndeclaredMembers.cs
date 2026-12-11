namespace TerseSharp.Core;

internal static class UndeclaredMembers
{
    private const string OnAnotherType = "; a member of a type you are not rewriting: add_member it, then retry with the retryWith token below - or, when it needs a type this edit declares, retry with allowErrors=true beside the token first, then add_member it: its gate sees both";

    public static string[]? Hint(string[] errors) => Collected(errors, Member) ?? UnwrittenNames.Hint(errors);

    public static string Remedy(IReadOnlyList<string> members, string? tool) =>
        members is [var first, ..] && first.Contains('.', StringComparison.Ordinal)
            ? Declared(members, tool)
            : UnwrittenNames.Remedy(members, tool);

    public static bool AnyIn(IReadOnlyList<string> errors) => errors.Any(static error =>
        error.StartsWith("CS0103 ", StringComparison.Ordinal) || Member(error) is not null);

    public static string[]? Collected(IReadOnlyList<string> errors, Func<string, string?> read)
    {
        if (errors.Count is 0)
            return null;

        var names = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var error in errors)
        {
            if (read(error) is not { } name)
                return null;

            names.Add(name);
        }

        return [.. names];
    }

    public static string? FirstQuoted(string error)
    {
        var message = error.AsSpan();
        var name = Quoted(ref message);

        return name.IsEmpty ? null : name.ToString();
    }

    private static string Declared(IReadOnlyList<string> members, string? tool) =>
        "the edit uses " + string.Join(", ", members) + ", which nothing declares - a typo is fixed in the edit; a member another pending edit adds: " + tool switch
        {
            "replace_symbol" => "retry with the retryWith token below plus add=[\"<that declaration>\"] addTo=\"<its type>\", so both land in ONE compile-gated edit",
            "edit_text" => "send the edit that declares it in the same edits=[...] batch: every .cs entry shares ONE compile gate" + OnAnotherType,
            "write_text" => "send the file that declares it in the same files=[...] batch: every .cs entry shares ONE compile gate" + OnAnotherType,
            _ => "declare it first with add_member, then retry with the retryWith token below",
        };

    private static string? Member(string error) =>
        error.StartsWith("CS0117 ", StringComparison.Ordinal) || error.StartsWith("CS1061 ", StringComparison.Ordinal)
            ? Qualified(error)
            : null;

    private static string? Qualified(string error)
    {
        var message = error.AsSpan();
        var type = Quoted(ref message);
        var member = Quoted(ref message);

        return type.IsEmpty || member.IsEmpty ? null : string.Concat(LastSegment(type), ".", member);
    }

    private static ReadOnlySpan<char> Quoted(ref ReadOnlySpan<char> text)
    {
        var open = text.IndexOf('\'');
        var close = open < 0 ? -1 : text[(open + 1)..].IndexOf('\'');

        if (close < 0)
            return [];

        var quoted = text.Slice(open + 1, close);
        text = text[(open + close + 2)..];

        return quoted;
    }

    private static ReadOnlySpan<char> LastSegment(ReadOnlySpan<char> type)
    {
        var open = type.IndexOf('<');
        var name = open < 0 ? type : type[..open];

        return name[(name.LastIndexOf('.') + 1)..];
    }
}
