using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class DroppedApply
{
    private const string Dropped = "MSBuild's out-of-process build host dropped the call ";

    public static Task<Result<string>> ApplyAsync(LoadedWorkspace workspace, Solution updated, IReadOnlyList<DocumentId> changed, EditOptions options, CancellationToken cancellationToken) =>
        GuardedAsync(
            new SolutionChange(workspace.Solution, updated, changed, workspace.Root),
            options,
            () => EditGate.ApplyAsync(workspace, updated, changed, options, cancellationToken),
            cancellationToken);

    internal static async Task<Result<string>> GuardedAsync(SolutionChange change, EditOptions options, Func<Task<Result<string>>> apply, CancellationToken cancellationToken)
    {
        try
        {
            return await apply().ConfigureAwait(false);
        }
        catch (Exception exception) when (!options.DryRun && Errors.IsBuildHostFailure(exception) && Errors.MissingSdk(exception) is null)
        {
            var landing = await LandingAsync(change, cancellationToken).ConfigureAwait(false);

            return Result.Fail<string>(new TerseError(TerseErrorCode.Transient, Described(exception, landing), Remedy(landing, options.Tool)));
        }
    }

    private static async Task<ILookup<Fate, string>> LandingAsync(SolutionChange change, CancellationToken cancellationToken)
    {
        List<(Fate Fate, string Path)> fates = [with(change.Changed.Count)];
        var orphaned = change.Changed.Any(id => Retired(change, id) is { } old && !File.Exists(old));

        foreach (var id in change.Changed)
        {
            if (change.After.GetDocument(id) is { FilePath: { Length: > 0 } path } document)
                fates.Add((await FateAsync(document, change.Before.GetDocument(id) is null, orphaned, cancellationToken).ConfigureAwait(false), PositionFormat.Relative(change.Root, path)));
            else if (Retired(change, id) is { } old && File.Exists(old))
                fates.Add((Fate.Leftover, PositionFormat.Relative(change.Root, old)));
        }

        return fates.ToLookup(static entry => entry.Fate, static entry => entry.Path);
    }

    private static string? Retired(SolutionChange change, DocumentId id) =>
        change.After.GetDocument(id) is null && change.Before.GetDocument(id) is { FilePath: { Length: > 0 } path } ? path : null;

    private static async Task<Fate> FateAsync(Document document, bool added, bool orphaned, CancellationToken cancellationToken)
    {
        var path = document.FilePath!;
        var text = (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();

        if (added && orphaned && !File.Exists(path))
            await AtomicWrite.TextAsync(path, text, CancellationToken.None).ConfigureAwait(false);

        return (await LandedWrites.HoldsAsync(path, text, cancellationToken).ConfigureAwait(false), added) switch
        {
            (true, true) => Fate.Added,
            (true, false) => Fate.Rewritten,
            _ => Fate.Missing,
        };
    }

    private static string Described(Exception exception, ILookup<Fate, string> landing)
    {
        string[] remaining = [.. landing[Fate.Missing], .. landing[Fate.Leftover]];
        var pending = remaining is [] ? string.Empty : "  not landed=" + string.Join(',', remaining);

        return string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}  landed={Landed(landing)}{pending}");
    }

    private static string Landed(ILookup<Fate, string> landing) =>
        string.Join(',', landing[Fate.Added].Concat(landing[Fate.Rewritten])) is { Length: > 0 } listed ? listed : "none";

    private static string Remedy(ILookup<Fate, string> landing, string tool) => (landing.Contains(Fate.Added), landing.Contains(Fate.Rewritten), landing.Contains(Fate.Missing), landing.Contains(Fate.Leftover)) switch
    {
        (false, false, _, _) => Dropped + "before any file changed on disk, so it is safe to " + Retry(tool),
        (_, _, false, false) => Dropped + "after every file reached disk. Do not retry - call analyze on " + Landed(landing) + " for the diagnostics this call could not report",
        (true, _, false, true) => Dropped + "after the new file reached disk, so both files declare the type. Do not retry - " + Deleted(landing[Fate.Leftover]) + ", which completes the move",
        (true, _, true, _) => Dropped + "halfway, so both files declare the type. First " + Deleted(landing[Fate.Added]) + ", then " + Retry(tool),
        _ => Dropped + "halfway. Read diff_text for the landed files, put back what they lost, then " + Retry(tool),
    };

    private static string Deleted(IEnumerable<string> paths) =>
        "delete " + string.Join(',', paths) + " with write_text delete=true force=true";

    private static string Retry(string tool) =>
        tool is "rename_symbol" ? "call move_type_to_file on the renamed type" : "retry the same call";

    private enum Fate
    {
        Missing,
        Added,
        Rewritten,
        Leftover,
    }
}
