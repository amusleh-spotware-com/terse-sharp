namespace TerseSharp.Server.Tools;

public sealed partial class FileTools
{
    private const string StillHeld = "nothing landed and every edit is still held - send the tokens below again, with usings= or allowErrors=true when the remedy names one, or through edit_text with edits=[{path, oldText, newText}] that correct the text they make";

    private const string StillHeldWhole = "nothing landed and every edit is still held - to replace that file on purpose send the tokens below to write_text with overwrite=true, which edit_text does not take";

    private const string Unheld = "nothing landed; the tokens below are still held, edits= is not - send it again, corrected, beside them";

    private readonly record struct HeldList(string Tokens, string Tool, string? Workspace, FileService.TextEdit[] Edits, IReadOnlyList<string>? Usings);

    private readonly record struct PlanCall(string Tokens, HeldLayer Sent, HeldLayer Layer, WriteOptions Options);

    private static bool IsPlan(HeldRetry retry) =>
        HeldTokens.AreSeveral(retry.Token)
        || EditTools.Held(retry.Token, "edit_text") is { Layer: not null, Edits.Count: 0 }
        || (EditTools.Held(retry.Token, "write_text") is { } whole && HeldTexts.Strays(whole, retry.Edits));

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
            held.SelectMany(static token => token.Targets).FirstOrDefault(static target => target.Length > 0) ?? string.Empty,
            async loaded => held.Select(token => EditTools.Elsewhere(token.Root, loaded.Root)).FirstOrDefault(static refusal => refusal is not null)
                ?? await TogetherAsync(loaded, held, list, options, cancellationToken).ConfigureAwait(false),
            true,
            cancellationToken);
    }

    private async Task<string> TogetherAsync(LoadedWorkspace loaded, RejectedEdit[] held, HeldList list, WriteOptions options, CancellationToken cancellationToken)
    {
        var sent = new HeldLayer(list.Usings, options.Force, options.Overwrite);
        var call = new PlanCall(list.Tokens, sent, HeldLayer.Over(held, sent), options);
        var files = new PlannedFiles(loaded.Root, (edit, token) => FileService.PlannedTextAsync(loaded, edit.Path ?? string.Empty, edit.Force || call.Layer.Force, token));

        if (await HeldPlan.MisfitAsync(files, held, cancellationToken).ConfigureAwait(false) is { } misfit)
            return Ended(misfit.Render(), Tokens(loaded.Root, call, list.Edits));

        var composed = await HeldPlan.ComposedAsync(files, list.Edits, cancellationToken).ConfigureAwait(false);

        return composed is { IsOk: true, Value: { } plan }
            ? await PlanAnswerAsync(loaded, plan, call, cancellationToken).ConfigureAwait(false)
            : Ended(composed.Error?.Render() + "\n" + Unheld, Sent(list.Tokens));
    }

    private async Task<string> PlanAnswerAsync(LoadedWorkspace loaded, HeldPlan plan, PlanCall call, CancellationToken cancellationToken)
    {
        if (plan.Files is [])
            return plan.Notes is [] ? Editless(call.Tokens).Render() : "0 files changed - every held edit already landed\n" + string.Join('\n', plan.Notes);

        if (ForeignEntry(loaded, plan.Files) is { } foreign)
            return Ended(foreign.Render(), Tokens(loaded.Root, call, plan.Added));

        var landed = await PlanLandedAsync(loaded, plan, call, cancellationToken).ConfigureAwait(false);
        var answer = Relisted(landed, call.Options.DryRun, () => Tokens(loaded.Root, call, plan.Added));

        return plan.Notes is [] ? answer : TrailingToken.Appended(answer, string.Join('\n', plan.Notes));
    }

    private static async Task<Result<string>> PlanLandedAsync(LoadedWorkspace loaded, HeldPlan plan, PlanCall call, CancellationToken cancellationToken)
    {
        var (layer, options) = (call.Layer, call.Options);
        var planned = layer.Usings is { } usings ? Array.ConvertAll(plan.Files, file => file with { Plan = file.Plan is { } origin ? origin with { Usings = usings } : null }) : plan.Files;
        var files = await FileService.ImportedPlanAsync(loaded, planned, cancellationToken).ConfigureAwait(false);

        return await LandedWrites.GuardedAsync(
            loaded.Root,
            files,
            options.DryRun,
            () => FileService.WriteTextManyAsync(
                loaded, files, options.DryRun, layer.Force, options.AllowErrors, options.Verbose, options.AllowPolicy, layer.Overwrite, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    internal static string Relisted(Result<string> result, bool dryRun, Func<string> tokens) => result switch
    {
        { Error: { Code: TerseErrorCode.Transient } dropped } => dropped.Render(),
        { Error: { } unrelated } when ReplacedContent.IsRefusal(unrelated) => Ended(unrelated.Render() + "\n" + StillHeldWhole, tokens()),
        { IsOk: true, Value: { } preview } when dryRun && Lands(preview) => Ended(preview, tokens() + " applies this preview"),
        { IsOk: true, Value: { } landed } when !dryRun || !RollbackLine.Any(landed) => landed,
        _ => Ended((result.Error?.Render() ?? result.Value) + "\n" + StillHeld, tokens()),
    };

    private static string Ended(string answer, string tokens) => answer + "\nretryWith=" + tokens;

    private static string Sent(string tokens) => string.Join(',', HeldTokens.Split(tokens));

    private static string Tokens(string root, PlanCall call, FileService.TextEdit[] added) => added is [] && call.Sent.IsPlain
        ? Sent(call.Tokens)
        : Sent(call.Tokens) + "," + RejectedEdits.Remember(
            root,
            "edit_text",
            Array.ConvertAll(added, static edit => edit.Path ?? string.Empty),
            Array.ConvertAll(added, static edit => edit.NewText ?? string.Empty),
            usings: call.Sent.Usings,
            edits: added,
            layer: call.Sent);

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

    private static TerseError Editless(string tokens) => Errors.Invalid(
        "retryWith=" + tokens + " holds only the usings=, force= or overwrite= sent beside other tokens, and no edit",
        "send the whole list the answer printed, which ends with that token");

    private static TerseError Unsplit() => Errors.Invalid(
        "several tokens land as they were issued, so path=, content=, files= and ifUnchangedSince= cannot say which one they change",
        "correct one token on its own with dryRun=true, which prints a new one, then send the list - or send the same list to edit_text with edits=[{path, oldText, newText}], which apply to the text the tokens make");
}
