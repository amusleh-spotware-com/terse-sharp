namespace TerseSharp.Server.Tools;

public sealed partial class FileTools
{
    private const string StillHeld = "nothing landed and every edit is still held - send the tokens below again, with usings= or allowErrors=true when the remedy names one, or through edit_text with edits=[{path, oldText, newText}] that correct the text they make";

    private readonly record struct HeldList(string Tokens, string Tool, string? Workspace, FileService.TextEdit[] Edits, IReadOnlyList<string>? Usings);

    private static bool IsPlan(HeldRetry retry) =>
        HeldTokens.AreSeveral(retry.Token) || (EditTools.Held(retry.Token, "write_text") is { } whole && HeldTexts.Strays(whole, retry.Edits));

    private Task<string> Planned(HeldRetry retry, CancellationToken cancellationToken)
    {
        var request = retry.Request;

        return Unplannable(retry) is { } refusal
            ? Task.FromResult(refusal.Render())
            : Together(
                new HeldList(retry.Token, "edit_text", retry.Workspace, retry.Edits, request.Usings),
                new WriteOptions(request.DryRun, request.Force, request.AllowErrors, request.Verbose, request.AllowPolicy),
                cancellationToken);
    }

    private Task<string> Listed(HeldList list, string? aimed, WriteOptions options, CancellationToken cancellationToken) =>
        aimed is null ? Together(list, options, cancellationToken) : Task.FromResult(Unsplit().Render());

    private Task<string> Together(HeldList list, WriteOptions options, CancellationToken cancellationToken)
    {
        var tokens = HeldTokens.Split(list.Tokens);
        var recalled = Array.ConvertAll(tokens, RejectedEdits.Recall);

        if (tokens is [])
            return Task.FromResult(Errors.Blank("retryWith").Render());

        if (Array.FindIndex(recalled, static held => !HeldTokens.Joins(held)) is var stray and >= 0)
            return Task.FromResult(Unjoined(tokens[stray], list.Tool));

        RejectedEdit[] held = [.. recalled.OfType<RejectedEdit>()];

        return Guarded(
            list.Workspace,
            held[0].Targets[0],
            async loaded => held.Select(token => EditTools.Elsewhere(token.Root, loaded.Root)).FirstOrDefault(static refusal => refusal is not null)
                ?? await TogetherAsync(loaded, held, list, options, cancellationToken).ConfigureAwait(false),
            true,
            cancellationToken);
    }

    private async Task<string> TogetherAsync(LoadedWorkspace loaded, RejectedEdit[] held, HeldList list, WriteOptions options, CancellationToken cancellationToken)
    {
        var files = new PlannedFiles(loaded.Root, (edit, token) => FileService.PlannedTextAsync(loaded, edit.Path ?? string.Empty, edit.Force || options.Force, token));
        var composed = await HeldPlan.ComposedAsync(files, held, list.Edits, cancellationToken).ConfigureAwait(false);

        if (composed is not { IsOk: true, Value: { } plan })
            return composed.Error?.Render() ?? string.Empty;

        if (plan.Files is [])
            return "0 files changed - every held edit already landed\n" + string.Join('\n', plan.Notes);

        if (ForeignEntry(loaded, plan.Files) is { } foreign)
            return foreign.Render();

        var landed = await PlanLandedAsync(loaded, plan, list.Usings ?? plan.Usings, options, cancellationToken).ConfigureAwait(false);
        var answer = Relisted(landed, options.DryRun, () => Tokens(loaded.Root, list.Tokens, plan.Added));

        return plan.Notes is [] ? answer : TrailingToken.Appended(answer, string.Join('\n', plan.Notes));
    }

    private static async Task<Result<string>> PlanLandedAsync(LoadedWorkspace loaded, HeldPlan plan, IReadOnlyList<string> usings, WriteOptions options, CancellationToken cancellationToken)
    {
        var files = await FileService.ImportedPlanAsync(loaded, plan.Files, usings, cancellationToken).ConfigureAwait(false);

        return await LandedWrites.GuardedAsync(
            loaded.Root,
            files,
            options.DryRun,
            () => FileService.WriteTextManyAsync(
                loaded, files, options.DryRun, options.Force, options.AllowErrors, options.Verbose, options.AllowPolicy, options.Overwrite || plan.Overwrite, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private static string Relisted(Result<string> result, bool dryRun, Func<string> tokens) => result switch
    {
        { IsOk: true, Value: { } preview } when dryRun && Lands(preview) => preview + "\nretryWith=" + tokens() + " applies this preview",
        { IsOk: true, Value: { } landed } when !dryRun || !RollbackLine.Any(landed) => landed,
        _ => (result.Error?.Render() ?? result.Value) + "\n" + StillHeld + "\nretryWith=" + tokens(),
    };

    private static string Tokens(string root, string sent, FileService.TextEdit[] added)
    {
        var held = string.Join(',', HeldTokens.Split(sent));

        return added is []
            ? held
            : held + "," + RejectedEdits.Remember(root, "edit_text", Array.ConvertAll(added, static edit => edit.Path ?? string.Empty), Array.ConvertAll(added, static edit => edit.NewText ?? string.Empty), edits: added);
    }

    private static string Unjoined(string token, string tool) => EditTools.Held(token, "edit_text") is null
        ? EditTools.Unknown(token, tool)
        : Errors.Invalid(
            token + " holds a move of rows or of a section, which lands on its own",
            "send retryWith=" + token + " alone, then the other tokens together").Render();

    private static TerseError? Unplannable(HeldRetry retry) => retry switch
    {
        { Request.Context: > 0 } => Errors.Invalid(
            "context= shows the lines around the edits of one token, and this call lands several edits as ONE change",
            "drop context=, or pass verbose=true for the diff"),
        { Direct: var direct } when direct != default => Errors.Invalid(
            "a top-level oldText, newText, section, place, occurrence or replaceAll does not say which of the held files it changes",
            "put it in edits=[{path, oldText, newText}], which apply to the text the tokens make"),
        _ => null,
    };

    private static TerseError Unsplit() => Errors.Invalid(
        "several tokens land as they were issued, so path=, content=, files= and ifUnchangedSince= cannot say which one they change",
        "correct one token on its own with dryRun=true, which prints a new one, then send the list - or send the same list to edit_text with edits=[{path, oldText, newText}], which apply to the text the tokens make");
}
