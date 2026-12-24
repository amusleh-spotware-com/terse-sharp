using System.Diagnostics;

namespace TerseSharp.Server.Tools;

public sealed partial class GitTools
{
    private static readonly string[] ProbeCommand = ["--no-optional-locks", "status", "--porcelain=v2", "-z", "--branch", "--no-ahead-behind", "--no-renames", "--ignore-submodules=none"];

    private static GitRead Skipped => new(Result.Ok(string.Empty), TimeSpan.Zero);

    private static async Task<Listing> ProbedListingAsync(ListingQuery query, ListingShape shape, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var probe = await ProbeAsync(query, cancellationToken).ConfigureAwait(false);
        var probeDone = Stopwatch.GetTimestamp();
        var numstat = await TrackedReadAsync(query, "--numstat", probe.Status.Tracked, cancellationToken).ConfigureAwait(false);
        var numstatDone = Stopwatch.GetTimestamp();
        var status = numstat.Answer.IsOk ? await TrackedReadAsync(query, "--name-status", probe.Status.Tracked, cancellationToken).ConfigureAwait(false) : numstat;
        var statusDone = Stopwatch.GetTimestamp();
        var untracked = status.Answer.IsOk ? await UntrackedReadAsync(query, probe.Status.Untracked, cancellationToken).ConfigureAwait(false) : status;
        var timing = new GitTiming(TimeSpan.Zero, new GitWait(Stopwatch.GetElapsedTime(started, probeDone), probe.Queued + numstat.Queued + status.Queued + untracked.Queued), Stopwatch.GetElapsedTime(probeDone, numstatDone), Stopwatch.GetElapsedTime(numstatDone, statusDone), Stopwatch.GetElapsedTime(statusDone));

        return untracked.Answer.IsOk
            ? new Listing(await RenderAsync(numstat.Answer.Value!, status.Answer.Value!, untracked.Answer.Value!, shape.Exclude, query.Paths, shape.MaxResults, shape.Outside, query.Scope.Staged ? null : Steer(query.BaseRef, query.Paths), shape.Chosen, new ListingRoot(query.Root, query.BaseRef?.Contains("..", StringComparison.Ordinal) is not true), cancellationToken).ConfigureAwait(false), timing)
            : new Listing(untracked.Answer.Error!.Render(), default);
    }

    private static async Task<Probed> ProbeAsync(ListingQuery query, CancellationToken cancellationToken)
    {
        if (query.BaseRef is { Length: > 0 })
            return new Probed(StatusProbe.Inconclusive, TimeSpan.Zero);

        var read = await GitRunner.ReadQueuedAsync(query.Root, [.. ProbeCommand, query.ListsUntracked ? "--untracked-files=all" : "--untracked-files=no", "--", .. query.Pathspecs], cancellationToken).ConfigureAwait(false);

        return new Probed(read.Answer.IsOk ? StatusProbe.Parse(read.Answer.Value) : StatusProbe.Inconclusive, read.Queued);
    }

    private static async Task<GitRead> TrackedReadAsync(ListingQuery query, string format, bool listed, CancellationToken cancellationToken) =>
        listed
            ? await GitRunner.ReadQueuedAsync(query.Root, Arguments([.. query.Scope.Command, format], query.BaseRef, query.Paths), cancellationToken).ConfigureAwait(false)
            : Skipped;

    private static async Task<GitRead> UntrackedReadAsync(ListingQuery query, bool listed, CancellationToken cancellationToken) =>
        query.ListsUntracked && listed
            ? await GitRunner.ReadQueuedAsync(query.Root, [.. OthersCommand, .. query.Pathspecs], cancellationToken).ConfigureAwait(false)
            : Skipped;

    internal readonly record struct GitWait(TimeSpan Probe, TimeSpan Queue);

    private readonly record struct Probed(StatusProbe Status, TimeSpan Queued);

    private readonly record struct ListingQuery(string Root, string? BaseRef, IReadOnlyList<string> Paths, ChangeScope Scope)
    {
        public bool ListsUntracked => BaseRef is not { Length: > 0 } && !Scope.Staged && Scope.Untracked;

        public IReadOnlyList<string> Pathspecs => Paths.Count is 0 ? WholeTree : Paths;
    }

    private readonly record struct ListingShape(string? Exclude, int MaxResults, string? Outside, bool Chosen);

    private static int Windowed(string diff, int skipped, int maxLines, List<string> lines)
    {
        if (diff.Length is 0)
            return 0;

        var total = 0;
        var budget = FileService.MaxResponseCharacters;

        foreach (var line in diff.AsSpan().EnumerateLines())
        {
            total++;

            if (total > skipped && lines.Count < maxLines)
                budget = Spent(line, budget, lines);
        }

        return total;
    }

    private static int Spent(ReadOnlySpan<char> line, int budget, List<string> lines)
    {
        var left = Math.Max(-1, budget) - line.Length - 1;

        if (left >= 0 || lines.Count is 0)
            lines.Add(Inline(line));

        return left;
    }

    private static string Inline(ReadOnlySpan<char> line) => line.Length <= FileService.MaxResponseCharacters
        ? new string(line)
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{line[..FileService.MaxResponseCharacters]}... (+{line.Length - FileService.MaxResponseCharacters} chars)");
}
