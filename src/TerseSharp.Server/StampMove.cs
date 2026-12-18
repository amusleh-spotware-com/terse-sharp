namespace TerseSharp.Server;

public static class StampMove
{

    public static string Appended(string text, string? note) =>
        note is null ? text
            : text.EndsWith('\n') ? string.Concat(text, note)
            : string.Concat(text, "\n", note);
}
