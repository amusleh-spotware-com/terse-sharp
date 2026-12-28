namespace TerseSharp.Core;

internal static class NewFilePreview
{
    private const string Hint = "dryRun - verbose=true shows a new file's text";

    public static string Plain(string path, int lines, string trailer) => Line(path, lines, trailer) + "  " + Hint;

    public static string Note(EditOptions options, DocumentDiff[] diffs) =>
        Array.Exists(diffs, diff => Withheld(options, diff)) ? Hint : "dryRun";

    public static string Rendered(ResponseBuilder response, EditOptions options, DocumentDiff[] diffs, string root)
    {
        foreach (var diff in diffs)
        {
            if (Withheld(options, diff))
                response.Line(Line(PositionFormat.Relative(root, diff.Path), diff.ChangedLines, diff.Schema));
            else
                response.Line(diff.Text).Line(string.Create(CultureInfo.InvariantCulture, $"changedLines={diff.ChangedLines}{diff.Schema}"));
        }

        return response.ToString();
    }

    private static bool Withheld(EditOptions options, DocumentDiff diff) =>
        diff.Created && options is { Tool: "write_text", DryRun: true, Verbose: false, Restored: false };

    private static string Line(string path, int lines, string trailer) =>
        string.Create(CultureInfo.InvariantCulture, $"{path}  new file  lines={lines}{trailer}");
}
