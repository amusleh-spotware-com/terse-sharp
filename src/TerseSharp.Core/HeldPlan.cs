namespace TerseSharp.Core;

public sealed record PlannedFile(FileService.FileWrite Write, string Token);

public sealed record HeldPlan(FileService.FileWrite[] Files, string[] Notes, string[] Usings, bool Overwrite, FileService.TextEdit[] Added)
{
    public const string Passed = "edits=";

    private const int MostFiles = 25;

    public static async Task<Result<HeldPlan>> ComposedAsync(PlannedFiles files, IReadOnlyList<RejectedEdit> held, IReadOnlyList<FileService.TextEdit> passed, CancellationToken cancellationToken)
    {
        foreach (var token in held)
        {
            if (await files.AddAsync(token, cancellationToken).ConfigureAwait(false) is { } refusal)
                return Result.Fail<HeldPlan>(refusal);
        }

        var addressed = Addressed(files.Writes(), passed);

        if (addressed.Error is { } unaddressed)
            return Result.Fail<HeldPlan>(unaddressed);

        var added = addressed.Value ?? [];

        if (await files.AddAsync(Layer(added), cancellationToken).ConfigureAwait(false) is { } stray)
            return Result.Fail<HeldPlan>(stray);

        return Bounded(new HeldPlan(files.Writes(), files.Notes(), Imports(held), held.All(static token => token.Edits is not null || token.Overwrite), added));
    }

    private static Result<HeldPlan> Bounded(HeldPlan plan) => plan.Files.Length <= MostFiles
        ? Result.Ok(plan)
        : Result.Fail<HeldPlan>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"the tokens change {plan.Files.Length} files, at most {MostFiles} are written in one call"),
            "send fewer tokens per call, the ones that need each other together"));

    private static string[] Imports(IReadOnlyList<RejectedEdit> held) => [.. held.SelectMany(static token => token.Usings).Distinct(StringComparer.Ordinal)];

    private static RejectedEdit Layer(FileService.TextEdit[] added) => new(Passed, string.Empty, "edit_text", [], [], [], null, [], Edits: added);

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
