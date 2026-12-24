namespace TerseSharp.Core;

internal static class UnwrittenNames
{
    public static string[]? Hint(string[] errors) => UndeclaredMembers.Collected(errors, Name);

    public static string Remedy(IReadOnlyList<string> names, string? tool) =>
        "the edit uses " + string.Join(", ", names) + ", which nothing in scope declares - a typo is fixed in the edit; a member the edited type still needs: " + tool switch
        {
            "replace_symbol" => "retry with the retryWith token below plus add=[\"<its declaration>\"], which lands it in the replaced member's type in ONE compile-gated edit",
            "replace_symbol_body" => "replace_symbol symbolId=\"<this member>\" declaration=\"<the whole member>\" add=[\"<its declaration>\"] lands both in ONE compile-gated edit - replace_symbol_body takes no add= - or add_member it first, then retry with the retryWith token below",
            "add_member" => "put its declaration in the same add_member call: declarations sent together land as ONE edit, in any order",
            "edit_text" => "send the edit that declares it in the same edits=[...] batch: every .cs entry shares ONE compile gate, and an entry with only path= and newText= creates a new file",
            "write_text" => "declare it in the content you send, or send the file that declares it in the same files=[...] batch",
            _ => "declare it first with add_member, then repeat this call",
        };

    public static string? TypeRemedy(IReadOnlyList<string> errors, string? tool) =>
        Landing(tool) is { } landing && UndeclaredMembers.Collected(errors, TypeName) is { } types
            ? "the edit uses " + string.Join(", ", types) + ", which nothing declares - a typo is fixed in the edit; a type a new file declares: " + landing
            : null;

    private static string? Landing(string? tool) => tool switch
    {
        "write_text" => "send that file in the same files=[...] batch: every .cs entry shares ONE compile gate",
        "edit_text" => "send that file in the same edits=[...] batch, as an entry with only path= and newText= - every .cs entry shares ONE compile gate - or, when it uses nothing this edit adds, write_text it first, then retry with the retryWith token below",
        "replace_symbol" or "replace_symbol_body" or "add_member" => "write_text it first with force=true, then retry with the retryWith token below - or, when that file uses what this edit adds, retry with allowErrors=true beside the token first, then write_text it: its gate sees both",
        _ => null,
    };

    private static string? Name(string error) =>
        error.StartsWith("CS0103 ", StringComparison.Ordinal) ? UndeclaredMembers.FirstQuoted(error) : null;

    private static string? TypeName(string error) =>
        error.StartsWith("CS0246 ", StringComparison.Ordinal) ? UndeclaredMembers.FirstQuoted(error) : null;
}
