using System.CommandLine;

namespace TerseSharp.Server.Reports;

internal static class ReportCommand
{
    private const int DefaultDays = 7;
    private const int MaxDays = 90;
    private const string Submit = "terse report submit";

    public static Command Create()
    {
        var days = new Option<int>("--days") { Description = "How many days back to look, 1-90.", DefaultValueFactory = _ => DefaultDays };
        var report = new Command("report", "Scan your Claude Code sessions and terse's own call log for problems with TerseSharp, and write a local report. Sends nothing; the submit subcommand does, after you approve each text.") { days, SubmitCommand() };

        days.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > MaxDays)
                result.AddError(string.Create(CultureInfo.InvariantCulture, $"--days takes 1 to {MaxDays}"));
        });

        report.SetAction(async (result, cancellationToken) =>
            Console.WriteLine(await ScanAsync(ClientRegistrar.Home(), ClientRegistrar.SessionFolders(), result.GetValue(days), DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false)));

        return report;
    }

    internal static async Task<string> ScanAsync(string home, IEnumerable<string> roots, int days, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var usage = await UsageScan.RunAsync(home, roots, days, now, cancellationToken).ConfigureAwait(false);

        if (usage.TotalCalls + usage.Logged.Count is 0)
            return string.Create(CultureInfo.InvariantCulture, $"no TerseSharp call found in the last {days} day(s) - nothing was written; pass --days to look further back");

        var folder = ReportFolder.Create(home, now);

        Directory.CreateDirectory(folder.Drafts);
        await AtomicWrite.TextAsync(folder.Summary, UsageReport.Summary(usage), workspaceDocument: false, cancellationToken).ConfigureAwait(false);
        await AtomicWrite.TextAsync(folder.Evidence, UsageReport.Evidence(usage), workspaceDocument: false, cancellationToken).ConfigureAwait(false);
        await AtomicWrite.TextAsync(folder.Names, string.Join('\n', usage.Projects.Order(StringComparer.Ordinal)), workspaceDocument: false, cancellationToken).ConfigureAwait(false);

        return Answer(usage, folder);
    }

    private static string Answer(Usage usage, ReportFolder folder) => string.Create(
        CultureInfo.InvariantCulture,
        $"""
        {usage.Sessions} session file(s), {usage.TotalCalls} TerseSharp call(s), {usage.Days} day(s) - nothing was sent
        summary   {folder.Summary}  (tool names, error names and numbers only)
        evidence  {folder.Evidence}  (PRIVATE, points into your sessions)
        drafts    {folder.Drafts}
        next: /terse-report in Claude Code writes the drafts, then '{Submit}' in your terminal sends the ones you approve
        """);

    private static Command SubmitCommand()
    {
        var target = new Argument<string?>("path") { Description = "A draft, or a folder of drafts. Omit for the newest report that has any.", Arity = ArgumentArity.ZeroOrOne };
        var submit = new Command("submit", "Show each draft and open it as a GitHub issue only if you answer y. Needs the GitHub CLI (gh) and a terminal.") { target };

        submit.SetAction((result, cancellationToken) => SubmitAsync(result.GetValue(target), Console.IsInputRedirected || Console.IsOutputRedirected, cancellationToken));

        return submit;
    }

    private static async Task<int> SubmitAsync(string? target, bool redirected, CancellationToken cancellationToken)
    {
        var drafts = redirected ? [] : ReportFolder.DraftsAt(ClientRegistrar.Home(), target);

        if (Refusal(target, redirected, drafts) is not { } refusal)
            return await new DraftSubmission(new GitHubIssues("gh"), Console.In, Console.Out, DiscardTyped).RunAsync(drafts, cancellationToken).ConfigureAwait(false);

        Console.WriteLine(refusal.Render());

        return 1;
    }

    private static TerseError? Refusal(string? target, bool redirected, string[] drafts) => (redirected, target, drafts) switch
    {
        (true, _, _) => Errors.Invalid("a person has to read and approve each text", "run '" + Submit + "' yourself, in your own terminal; in Git Bash put winpty before it"),
        (_, { Length: > 0 }, _) when !Path.Exists(target) => Errors.Invalid("'" + target + "' does not exist", "pass the path of a draft, or none for the newest report that has any"),
        (_, _, []) => Errors.Invalid("no draft to send", "run /terse-report in Claude Code first, or pass the path of a draft"),
        _ => null,
    };

    private static void DiscardTyped()
    {
        while (Console.KeyAvailable)
            Console.ReadKey(intercept: true);
    }
}
