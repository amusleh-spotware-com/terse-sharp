namespace TerseSharp.Core;

public sealed record HeldMove(string Path, FileService.EditRequest Request, FileService.TextEdit[] Edits, FileService.TextRow[] Rows)
{
    public string[] Texts() =>
        [.. Rows.SelectMany(static row => new[] { row.Row, row.NewText }).Concat(Edits.Select(static edit => edit.NewText)).Append(Request.Row).Append(Request.Section).Append(Request.NewText).OfType<string>()];
}
