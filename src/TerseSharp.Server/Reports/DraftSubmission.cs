namespace TerseSharp.Server.Reports;

internal sealed class DraftSubmission(IIssueTracker tracker, TextReader input, TextWriter output, Action discardTyped)
{
    public const int MaxDrafts = 3;

    private const string Rule = "----------------------------------------------------------------";

    private static string SeenAgain => "Also seen with " + UsageReport.Product + ".";

    public async Task<int> RunAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (await tracker.ReadyAsync(cancellationToken).ConfigureAwait(false) is { Error: { } missing })
            return await ByHandAsync(missing, paths).ConfigureAwait(false);

        var failed = 0;

        foreach (var path in paths.Take(MaxDrafts))
            failed += await ReviewAsync(path, cancellationToken).ConfigureAwait(false) ? 0 : 1;

        if (paths.Count > MaxDrafts)
            await SayAsync(string.Create(CultureInfo.InvariantCulture, $"{paths.Count - MaxDrafts} more draft(s) left - one run handles {MaxDrafts}; pass the path of one to send it")).ConfigureAwait(false);

        return failed is 0 ? 0 : 1;
    }

    private async Task<int> ByHandAsync(TerseError missing, IReadOnlyList<string> paths)
    {
        await SayAsync(missing.Render()).ConfigureAwait(false);
        await SayAsync("or paste each draft yourself at " + GitHubIssues.NewIssue).ConfigureAwait(false);

        foreach (var path in paths)
            await SayAsync("  " + path).ConfigureAwait(false);

        return 1;
    }

    private async Task<bool> ReviewAsync(string path, CancellationToken cancellationToken)
    {
        var draft = IssueDraft.Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));

        if (draft.Problems() is { Count: > 0 } problems)
        {
            await SayAsync("NOT SENT " + path + "\n  " + string.Join("\n  ", problems)).ConfigureAwait(false);

            return false;
        }

        var search = await KnownAsync(draft, cancellationToken).ConfigureAwait(false);

        if (search is not { IsOk: true, Value: { } known })
        {
            await SayAsync("NOT SENT " + path + "\n  " + search.Error?.Render()).ConfigureAwait(false);

            return false;
        }

        await ShowAsync(draft, known, await ReportFolder.PrivateNamesAsync(path, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);

        return await SendAsync(path, draft, await AskAsync(known, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<IReadOnlyList<KnownIssue>>> KnownAsync(IssueDraft draft, CancellationToken cancellationToken)
    {
        var same = await tracker.SearchAsync('"' + draft.Marker + "\" in:body", cancellationToken).ConfigureAwait(false);

        return same is { IsOk: true, Value.Count: 0 }
            ? await tracker.SearchAsync(draft.Tool + " in:title,body", cancellationToken).ConfigureAwait(false)
            : same;
    }

    private async Task ShowAsync(IssueDraft draft, IReadOnlyList<KnownIssue> known, IReadOnlyList<string> privateNames)
    {
        await SayAsync(Rule + "\n" + draft.Title + "\n\n" + draft.Published + Rule).ConfigureAwait(false);

        if (draft.Named(privateNames) is { Count: > 0 } named)
            await SayAsync("WARNING this text names something of yours: " + string.Join(", ", named)).ConfigureAwait(false);

        if (known.Count is 0)
            return;

        await SayAsync("Issues that may already cover it:").ConfigureAwait(false);

        foreach (var issue in known)
            await SayAsync(string.Create(CultureInfo.InvariantCulture, $"  #{issue.Number} {issue.State.ToLowerInvariant()}  {IssueDraft.Visible(issue.Title)}")).ConfigureAwait(false);
    }

    private async Task<int?> AskAsync(IReadOnlyList<KnownIssue> known, CancellationToken cancellationToken)
    {
        discardTyped();

        while (true)
        {
            await SayAsync("This will be PUBLIC on github.com/" + GitHubIssues.Repository + ".").ConfigureAwait(false);
            await output.WriteAsync(("y = open the issue, n = skip" + (known.Count is 0 ? string.Empty : ", <number> = only comment \"" + SeenAgain + "\" on that issue") + ": ").AsMemory(), CancellationToken.None).ConfigureAwait(false);

            switch ((await input.ReadLineAsync(cancellationToken).ConfigureAwait(false))?.Trim().TrimStart('#'))
            {
                case "y" or "Y":
                    return 0;
                case null or "n" or "N":
                    return null;
                case var typed when int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && known.Any(issue => issue.Number == number):
                    return number;
            }
        }
    }

    private async Task<bool> SendAsync(string path, IssueDraft draft, int? answer, CancellationToken cancellationToken)
    {
        if (answer is not { } number)
        {
            await SayAsync("skipped, the draft stays at " + path).ConfigureAwait(false);

            return true;
        }

        var sent = number is 0
            ? await tracker.OpenAsync(draft.Title, draft.Published, cancellationToken).ConfigureAwait(false)
            : await tracker.CommentAsync(number, SeenAgain, cancellationToken).ConfigureAwait(false);

        await SayAsync(sent.Error?.Render() ?? "sent " + sent.Value).ConfigureAwait(false);

        if (sent.IsOk)
            Archive(path);

        return sent.IsOk;
    }

    private Task SayAsync(string line) => output.WriteLineAsync(line.AsMemory(), CancellationToken.None);

    private static void Archive(string path)
    {
        var folder = Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(path), "sent"));

        File.Move(path, Path.Join(folder.FullName, Path.GetFileName(path)), overwrite: true);
    }
}
