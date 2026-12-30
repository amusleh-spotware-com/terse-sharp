namespace TerseSharp.Server.Tools;

internal static class PolicyNote
{
    public const string Reword = "edit_text takes this token too, with edits [{oldText, newText}] that change only the wrong lines of the held text";

    private const string Opening = "the text is held and the policy refuses it as issued, so send the token with only the correction: ";

    public static string Previewed(string tool, string preview, int payloads) =>
        RollbackLine.Compiled(preview) ? RetryNote.Previewed(tool) : For(tool, payloads);

    public static string For(string tool, int payloads) => Opening + (tool, payloads) switch
    {
        ("write_text", > 1) => Reword + ", each naming its path, or files= here replaces whole files",
        ("write_text", _) => Reword,
        ("edit_text", > 1) => "edits= in the order they were held, {} keeps one",
        ("edit_text", _) => "newText= alone replaces the held one",
        ("replace_symbol", > 1) => "fix=[\"<index>=<corrected declaration>\"] replaces only the wrong entries",
        ("add_member", > 1) => "declarations=, one entry per held declaration",
        ("replace_symbol_body", _) => "body= with the corrected body",
        ("replace_symbol", _) => "declaration= with the corrected declaration, or fix=[\"add:<index>=<corrected helper>\"] for a held add= entry",
        _ => "declaration= with every held member, the corrected one among them, because it replaces them all",
    };
}
