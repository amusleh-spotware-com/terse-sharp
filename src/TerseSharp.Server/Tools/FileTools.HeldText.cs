namespace TerseSharp.Server.Tools;

public sealed partial class FileTools
{
    private readonly record struct HeldRetry(string Token, string? Workspace, FileService.EditRequest Request, FileService.TextEdit Direct, FileService.TextEdit[] Edits)
    {
        public FileService.TextEdit[] Sent => (Edits, Direct) switch
        {
            ({ Length: > 0 }, _) => Edits,
            (_, { OldText.Length: > 0 } or { Section.Length: > 0 }) => [Direct],
            _ => [],
        };
    }

    private Task<string> Retried(HeldRetry retry, CancellationToken cancellationToken) =>
        EditTools.Held(retry.Token, "edit_text") is { Move: { } move } held
            ? Moving(held, move, retry, cancellationToken)
            : Resent(retry, cancellationToken);

    private Task<string> Resent(HeldRetry retry, CancellationToken cancellationToken) =>
        (IsPlan(retry), HeldWhole(retry)) switch
        {
            (true, _) => Planned(retry, cancellationToken),
            (_, { } written) => Reworded(Unusable(retry) is { } refusal ? Result.Fail<RejectedEdit>(refusal) : HeldTexts.Edited(written, retry.Sent), retry, cancellationToken),
            _ => Reedited(retry.Token, retry.Workspace, retry.Request, (root, held) => HeldEdits.Corrected(root, held, retry.Direct, retry.Edits), cancellationToken),
        };

    private static RejectedEdit? HeldWhole(HeldRetry retry) =>
        retry.Sent.Length > 0 || retry.Direct.NewText is not null ? EditTools.Held(retry.Token, "write_text") : null;

    private Task<string> Reworded(Result<RejectedEdit> edited, HeldRetry retry, CancellationToken cancellationToken)
    {
        if (edited is not { IsOk: true, Value: { } held })
            return Task.FromResult(edited.Error?.Render() ?? string.Empty);

        var request = retry.Request;
        var options = new WriteOptions(request.DryRun, request.Force || Array.Exists(retry.Sent, static edit => edit.Force), request.AllowErrors, request.Verbose, request.AllowPolicy);
        string[]? usings = request.Usings is { } named ? [.. named] : null;

        return held.Targets.Count > 1
            ? ReplayedMany(held, retry.Workspace, null, null, usings, options, cancellationToken)
            : ReplayedOne(held, retry.Workspace, null, null, usings, options, cancellationToken);
    }

    private static TerseError? Unusable(HeldRetry retry) => retry switch
    {
        { Request.Context: > 0 } => Errors.Invalid(
            "context= shows lines around an edit of a file on disk, and this token holds a whole write_text file",
            "drop context=, or pass verbose=true for the diff"),
        { Edits.Length: > 0, Direct: { OldText.Length: > 0 } or { NewText: not null } or { Section.Length: > 0 } } => Errors.Invalid(
            "edits= was passed together with a top-level oldText, newText or section, and the top-level edit would have been silently dropped",
            "put every edit in edits=, or send the single edit without edits="),
        { Sent: [] } => Errors.Invalid(
            "newText= came without oldText=, and this token holds a whole write_text file",
            "pass the wrong lines as oldText= beside it, or replay the token with write_text content= to replace the whole file"),
        _ => null,
    };
}
