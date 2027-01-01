namespace TerseSharp.Server.Tools;

public sealed partial class FileTools
{
    private static EditTools.Carry Unresolved(string target, FileService.EditRequest sent, FileService.TextEdit[]? edits, FileService.TextRow[]? rows, string? stamp) => (stamp, sent.ToPath) switch
    {
        ({ Length: > 0 }, _) => default,
        (_, { Length: > 0 } toPath) => MoveCarry(toPath, new HeldMove(target, sent, edits ?? [], rows ?? [])),
        _ when edits is { Length: > 0 } && string.Concat(sent.OldText, sent.NewText, sent.Section).Length > 0 => default,
        _ => EditCarry(target, sent, edits),
    };

    private static EditTools.Carry MoveCarry(string toPath, HeldMove move) => new("edit_text", [move.Path, toPath], move.Texts(), Move: move);

    private Task<string> Moving(RejectedEdit held, HeldMove move, HeldRetry retry, CancellationToken cancellationToken) =>
        retry.Direct != default || retry.Edits.Length > 0
            ? Task.FromResult(Errors.Invalid(
                $"{retry.Token} holds a move of rows or of a section, which takes no correction",
                "send the token with workspace= and the flags alone, or send the corrected move without retryWith=").Render())
            : Guarded(
                retry.Workspace,
                move.Path,
                async loaded => EditTools.Elsewhere(held.Root, loaded.Root)
                    ?? await EditedAsync(loaded, move.Path, Resumed(move.Request, retry.Request), move.Request.NewText is { Length: > 0 } text ? text : null, move.Edits, move.Rows, cancellationToken).ConfigureAwait(false),
                TouchesCSharp(move.Path, move.Edits),
                cancellationToken);

    private static FileService.EditRequest Resumed(FileService.EditRequest held, FileService.EditRequest asked) => asked with
    {
        OldText = held.OldText,
        NewText = held.NewText,
        Section = held.Section,
        Occurrence = held.Occurrence,
        Place = held.Place,
        ToPath = held.ToPath,
        Row = held.Row,
        ReplaceAll = held.ReplaceAll,
        Force = asked.Force || held.Force,
        Usings = asked.Usings ?? held.Usings,
    };
}
