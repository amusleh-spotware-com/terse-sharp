namespace TerseSharp.Core;

public static partial class FileService
{
    private static string Shown(PendingWrite entry, TextWrite write, bool inside)
    {
        var path = inside ? entry.Path : entry.Full;

        return Withheld(entry, write)
            ? NewFilePreview.Plain(inside ? path : "outside-workspace  " + path, CountLines(entry.After), SkillBudget.Trailer(path, entry.Before, entry.After))
            : DiffResponse("write_text", path, entry.Before, entry.After, write.DryRun, write.Verbose, inside ? null : entry.Full);
    }

    private static bool Withheld(PendingWrite entry, TextWrite write) =>
        write is { DryRun: true, Verbose: false, Restored: false } && !File.Exists(entry.Full) && !EscapedMarkup(entry.Path, entry.After);
}
