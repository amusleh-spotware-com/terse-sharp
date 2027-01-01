namespace TerseSharp.Core;

public sealed record PlannedFile(FileService.FileWrite Write, string Token);

public sealed record HeldPlan(FileService.FileWrite[] Files, string[] Notes, FileService.TextEdit[] Added)
{
    public const string Passed = "edits=";

    private const int MostFiles = 25;

    public static async Task<TerseError?> MisfitAsync(PlannedFiles files, IReadOnlyList<RejectedEdit> held, CancellationToken cancellationToken)
    {
        foreach (var token in held)
        {
            var placed = Placed(files, token);
            var misfit = placed.Value is { } addressed ? await files.AddAsync(addressed, cancellationToken).ConfigureAwait(false) : placed.Error;

            if (misfit is not null)
                return misfit;
        }

        return null;
    }

    public static async Task<Result<HeldPlan>> ComposedAsync(PlannedFiles files, IReadOnlyList<FileService.TextEdit> passed, HeldLayer sent, CancellationToken cancellationToken)
    {
        var addressed = Addressed(files.Writes(), passed);

        if (addressed.Error is { } unaddressed)
            return Result.Fail<HeldPlan>(unaddressed);

        var added = addressed.Value ?? [];

        return await files.AddAsync(Layer(added, sent), cancellationToken).ConfigureAwait(false) is { } misfit
            ? Result.Fail<HeldPlan>(misfit)
            : Bounded(new HeldPlan(files.Writes(), files.Notes(), added));
    }

    private static Result<HeldPlan> Bounded(HeldPlan plan) => plan.Files.Length <= MostFiles
        ? Result.Ok(plan)
        : Result.Fail<HeldPlan>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"the tokens change {plan.Files.Length} files, at most {MostFiles} are written in one call"),
            "send fewer tokens per call, the ones that need each other together"));

    private static RejectedEdit Layer(FileService.TextEdit[] added, HeldLayer sent) => new(Passed, string.Empty, "edit_text", [], [], [], null, [], Edits: added, Layer: sent);

    private static Result<RejectedEdit> Placed(PlannedFiles files, RejectedEdit token)
    {
        if (token is not { Layer: not null, Edits: { } edits })
            return Result.Ok(token);

        var addressed = Addressed(files.Writes(), edits);

        return addressed.Error is { } unaddressed ? Result.Fail<RejectedEdit>(unaddressed) : Result.Ok(token with { Edits = addressed.Value });
    }

    private static Result<FileService.TextEdit[]> Addressed(FileService.FileWrite[] planned, IReadOnlyList<FileService.TextEdit> passed)
    {
        var sole = planned is [var only] ? only.Path : null;
        FileService.TextEdit[] added = [.. passed.Select(edit => edit.Path is { Length: > 0 } ? edit : edit with { Path = sole })];

        return Array.FindIndex(added, static edit => edit.Path is null) is var missing and >= 0
            ? Result.Fail<FileService.TextEdit[]>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"edits[{missing}] carries no path and the tokens change {planned.Length} files"),
                "give every entry its own path="))
            : Result.Ok(added);
    }
}
