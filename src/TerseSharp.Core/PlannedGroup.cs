namespace TerseSharp.Core;

internal sealed record PlannedGroup(RejectedEdit Held, string Full, FileService.TextEdit[] Edits)
{
    public string Path => Edits[0].Path ?? Full;

    public bool IsForced => Held.Layer is { Force: true } || Array.Exists(Edits, static edit => edit.Force);

    public FileService.TextEdit Asked => Edits[0] with { Force = IsForced };

    public FileService.FileWrite Opened(string text) => new(Path, text) { Plan = PlannedOrigin.Edited(text) };

    public FileService.FileWrite? Creation(TerseError missing) =>
        missing.Code is TerseErrorCode.DocumentNotFound && Edits is [var only] && FileService.Creates(only)
            ? new(Path, only.NewText ?? string.Empty, IsForced) { Plan = PlannedOrigin.Edited(string.Empty) }
            : null;
}
