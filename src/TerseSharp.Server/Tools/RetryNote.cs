
namespace TerseSharp.Server.Tools;

internal static class RetryNote
{
    private const string Writer = "write_text";

    public static readonly string[] Tools = ["replace_symbol", "replace_symbol_body", "add_member", Writer, "edit_text"];

    public static string Unpreviewed(int later, bool held) => string.Create(
        CultureInfo.InvariantCulture,
        $"{later} edit(s) past the 25th were not previewed{(held ? "; the token holds the whole batch" : string.Empty)}");

    public static string Unlanded(int missed, int later) => (missed, later) switch
    {
        (0, _) => string.Create(CultureInfo.InvariantCulture, $"held {later} edit(s) past the 25th, not tried yet - send the token alone"),
        (1, 0) => "held the FAILED edit - send the token with the corrected oldText= alone",
        (_, 0) => string.Create(CultureInfo.InvariantCulture, $"held {missed} FAILED edits - send the token with edits=[{{oldText}}, ...] in that order; {{}} keeps one as it is"),
        _ => string.Create(CultureInfo.InvariantCulture, $"held {missed} FAILED edit(s), then {later} past the 25th - send the token with edits=[{{oldText}}, ...] in that order; {{}} keeps one as it is"),
    };

    public static string For(string tool, TerseErrorCode code, int payloads) => code is TerseErrorCode.PolicyViolation ? PolicyNote.For(tool, payloads) : tool switch
    {
        "replace_symbol" => ReplaceSymbol(code, payloads),
        "add_member" => AddMember(code, payloads),
        Writer => WriteText(code, payloads),
        "edit_text" => "the rejected edits and their usings= are held, so the retry names the token - plus usings= or allowErrors=true when the remedy names one - instead of re-sending the snippets; edits= beside it corrects them in the order they were held, {} keeps one",
        "replace_symbol_body" => code is TerseErrorCode.CompileRegression
            ? "the rejected body and its usings= are held, so the retry names the token instead of re-sending them"
            : "the body is held, so the retry is the token plus a corrected symbolId= and nothing else",
        _ => "the rejected text is held, so the retry names the token instead of re-sending it",
    };

    private static string ReplaceSymbol(TerseErrorCode code, int payloads) => (code, payloads) switch
    {
        (TerseErrorCode.CompileRegression, > 1) => "the rejected declarations, their add= and their usings= are held, so the retry names the token, and fix=[\"<index>=<corrected declaration>\"] replaces only the entries that were wrong",
        (TerseErrorCode.CompileRegression, _) => "the rejected declaration, its add= and its usings= are held, so the retry names the token instead of re-sending them",
        (_, > 1) => "the declarations are held, so the retry is the token plus a corrected symbolIds= - one entry per held declaration - or fix=[\"<index>=<corrected declaration>\"] to replace only the entries that were wrong",
        _ => "the declaration is held, so the retry is the token plus a corrected symbolId= and nothing else",
    };

    private const string ChangeBeside = " - and when an existing member must change with them, such as the constructor that assigns a new field, replace_symbol takes this same token with append set and lands them beside that member in ONE edit";

    private static string AddMember(TerseErrorCode code, int payloads) => (code, payloads) switch
    {
        (TerseErrorCode.NameTaken, _) => "the token holds the batch WITHOUT the declarations those types already have, so retryWith alone lands the rest; when an existing member must change as well, replace_symbol takes this same token with append set and symbolIds=[\"<that member>\"] declarations=[\"<its new text>\"]",
        (TerseErrorCode.CompileRegression, > 1) => "the rejected declarations and their usings= are held, so the retry names the token plus a corrected declarations= - one entry per held declaration" + ChangeBeside,
        (TerseErrorCode.CompileRegression, _) => "the rejected declaration and its usings= are held, so the retry names the token instead of re-sending them" + ChangeBeside,
        (_, > 1) => "the declarations are held, so the retry is the token plus a corrected typeSymbolIds= - one entry per held declaration",
        _ => "the declaration is held, so the retry is the token plus a corrected typeSymbolId= and nothing else",
    };

    private static string WriteText(TerseErrorCode code, int payloads) => (code, payloads) switch
    {
        (TerseErrorCode.InvalidArgument, > 1) => "every file of the batch is held, so the retry is the token plus force=true or overwrite=true, whichever the remedy names, and nothing else",
        (_, > 1) => "every file of the batch is held, so the retry names the token - plus usings= or allowErrors=true when the remedy names one, or files= with only the corrected files - instead of re-sending them",
        (TerseErrorCode.CompileRegression, _) => "the rejected content, its usings= and its force= are held, so the retry names the token - plus usings= or allowErrors=true when the remedy names one - instead of re-sending the file - a content= you pass replaces the held one, and " + PolicyNote.Reword,
        (TerseErrorCode.InvalidArgument, _) => "the content is held, so the retry is retryWith=<the token below> plus the one flag the remedy names - force=true for a new or uncompiled .cs file, overwrite=true for a rewrite - or a corrected path=; content= again re-sends the whole file",
        _ => "the content is held, so the retry is the token plus a corrected path= and nothing else",
    };

    public const string RolledBack = "the previewed edit is held and would be rolled back as issued - land the declarations the errors name first, then replay the token alone, which is compile-gated again; replace_symbol also takes it with append set, the members the errors name as its symbolIds and their new text as its declarations, and lands everything in ONE edit";
    public const string Unwritten = "the previewed content is held and would be rolled back as issued - replay the token beside the usings= the remedy names, or alone once the declarations the errors name exist; content= beside a one-file token replaces what it holds, and files= beside any token replaces only the files it names; " + PolicyNote.Reword;

    public const string Sealed = "the token holds the same edit with sealed added to every class named above, so retryWith alone lands it sealed";

    public static string Previewed(string tool) => tool is Writer ? Unwritten : RolledBack;

    public const string Unplaced = "the token holds the declarations WITHOUT the placement this refusal names, so retryWith alone appends them at the end of each type - pass before=, after= or position= beside it to place them instead";
}
