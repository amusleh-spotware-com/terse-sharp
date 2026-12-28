using TerseSharp.Core;
using TerseSharp.Server.Reports;

namespace TerseSharp.UnitTests.Reports;

public sealed class DraftSubmissionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "terse-report-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTracker tracker = new();
    private readonly StringWriter output = new();

    public void Dispose()
    {
        output.Dispose();

        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task RunAsync_WhenApproved_OpensExactlyTheTextItShowedAndArchivesTheDraft()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        Assert.Equal(0, await RunAsync("y\n", draft));

        var (title, body) = Assert.Single(tracker.Opened);

        Assert.Equal("find_usages misses a caller", title);
        Assert.Contains(title + "\n\n" + body, output.ToString(), StringComparison.Ordinal);
        Assert.Contains("This will be PUBLIC", output.ToString(), StringComparison.Ordinal);
        Assert.Contains(body, Assert.Single(tracker.Discarded), StringComparison.Ordinal);
        Assert.DoesNotContain("This will be PUBLIC", tracker.Discarded[0], StringComparison.Ordinal);
        Assert.False(File.Exists(draft));
        Assert.True(File.Exists(Path.Combine(root, "drafts", "sent", "1.md")));
    }

    [Theory]
    [InlineData("n\n")]
    [InlineData("")]
    [InlineData("yes please\nn\n")]
    [InlineData("99\nn\n")]
    [InlineData("0\nn\n")]
    public async Task RunAsync_WithoutAPlainYes_SendsNothingAndKeepsTheDraft(string typed)
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        tracker.Known = [new(32, "find_usages is slow", "OPEN")];

        Assert.Equal(0, await RunAsync(typed, draft));
        Assert.Empty(tracker.Opened);
        Assert.Empty(tracker.Commented);
        Assert.True(File.Exists(draft));
    }

    [Fact]
    public async Task RunAsync_WithAListedNumber_OnlyCommentsTheVersionOnThatIssue()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        tracker.Known = [new(32, "find_usages\u001b is slow", "OPEN")];

        Assert.Equal(0, await RunAsync("#32\n", draft));
        Assert.Empty(tracker.Opened);
        Assert.Equal((32, "Also seen with " + UsageReport.Product + "."), Assert.Single(tracker.Commented));
        Assert.Contains("#32 open  find_usages is slow", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ForADraftHoldingAUserPath_RefusesItWithoutAsking()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good + @"C:\Users\ann\app");

        Assert.Equal(1, await RunAsync("y\n", draft));
        Assert.Empty(tracker.Opened);
        Assert.Empty(tracker.Searched);
        Assert.Contains("NOT SENT " + draft, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_ForADraftNamingAScannedProject_WarnsBeforeAsking()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good + "seen in SecretApp");

        await File.WriteAllTextAsync(Path.Combine(root, "private-names.txt"), "SecretApp\nOther", TestContext.Current.CancellationToken);
        await RunAsync("n\n", draft);

        Assert.Contains("WARNING this text names something of yours: SecretApp", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_LooksForTheSameReportFirstAndForTheToolOnlyWhenThereIsNone()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        await RunAsync("n\n", draft);

        Assert.Equal(['"' + IssueDraft.Parse(IssueDraftTests.Good).Marker + "\" in:body", "find_usages in:title,body"], tracker.Searched);
    }

    [Fact]
    public async Task RunAsync_WhenGitHubIsNotReachable_NamesTheFilesAndThePageAndSendsNothing()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        tracker.Down = true;

        Assert.Equal(1, await RunAsync("y\n", draft));
        Assert.Empty(tracker.Opened);
        Assert.Contains(GitHubIssues.NewIssue, output.ToString(), StringComparison.Ordinal);
        Assert.Contains(draft, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_WhenOpeningFails_KeepsTheDraftAndAnswersFailure()
    {
        var draft = await DraftAsync("1.md", IssueDraftTests.Good);

        tracker.Refuses = true;

        Assert.Equal(1, await RunAsync("y\n", draft));
        Assert.True(File.Exists(draft));
    }

    [Fact]
    public async Task RunAsync_ForFiveDrafts_HandlesThreeAndCountsTheRest()
    {
        var drafts = new List<string>();

        foreach (var name in new[] { "1.md", "2.md", "3.md", "4.md", "5.md" })
            drafts.Add(await DraftAsync(name, IssueDraftTests.Good));

        await RunAsync("y\ny\ny\ny\ny\n", [.. drafts]);

        Assert.Equal(3, tracker.Opened.Count);
        Assert.Contains("2 more draft(s) left", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftsAt_WithNoTarget_TakesTheNewestReportThatHasDraftsAndNeverASentOne()
    {
        var older = Path.Combine(ReportFolder.All(root), "20261201-000000", "drafts");
        var newer = Path.Combine(ReportFolder.All(root), "20261202-000000", "drafts");

        Directory.CreateDirectory(older);
        Directory.CreateDirectory(Path.Combine(newer, "sent"));
        await File.WriteAllTextAsync(Path.Combine(older, "1.md"), IssueDraftTests.Good, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(newer, "sent", "2.md"), IssueDraftTests.Good, TestContext.Current.CancellationToken);

        Assert.Equal([Path.Combine(older, "1.md")], ReportFolder.DraftsAt(root, null));
        Assert.Equal([Path.Combine(older, "1.md")], ReportFolder.DraftsAt(root, Path.GetDirectoryName(older)));
        Assert.Empty(ReportFolder.DraftsAt(root, Path.Combine(root, "absent")));
    }

    private async Task<string> DraftAsync(string name, string text)
    {
        var path = Path.Combine(root, "drafts", name);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);

        return path;
    }

    private Task<int> RunAsync(string typed, params string[] drafts) =>
        new DraftSubmission(tracker, new StringReader(typed), output, () => tracker.Discarded.Add(output.ToString())).RunAsync(drafts, TestContext.Current.CancellationToken);

    private sealed class FakeTracker : IIssueTracker
    {
        private static readonly TerseError Failure = Errors.Invalid("down", "retry");

        public bool Down { get; set; }

        public bool Refuses { get; set; }

        public IReadOnlyList<KnownIssue> Known { get; set; } = [];

        public List<(string Title, string Body)> Opened { get; } = [];

        public List<(int Number, string Body)> Commented { get; } = [];

        public List<string> Searched { get; } = [];

        public List<string> Discarded { get; } = [];

        public Task<Result<string>> ReadyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Down ? Result.Fail<string>(Failure) : Result.Ok(string.Empty));

        public Task<Result<IReadOnlyList<KnownIssue>>> SearchAsync(string query, CancellationToken cancellationToken)
        {
            Searched.Add(query);

            return Task.FromResult(Result.Ok(Known));
        }

        public Task<Result<string>> OpenAsync(string title, string body, CancellationToken cancellationToken)
        {
            if (Refuses)
                return Task.FromResult(Result.Fail<string>(Failure));

            Opened.Add((title, body));

            return Task.FromResult(Result.Ok("https://github.com/x/y/issues/1"));
        }

        public Task<Result<string>> CommentAsync(int number, string body, CancellationToken cancellationToken)
        {
            Commented.Add((number, body));

            return Task.FromResult(Result.Ok("https://github.com/x/y/issues/32#c"));
        }
    }
}
