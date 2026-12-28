using System.Text.Json;

namespace TerseSharp.Server.Reports;

internal sealed record KnownIssue(int Number, string Title, string State);

internal interface IIssueTracker
{
    Task<Result<string>> ReadyAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<KnownIssue>>> SearchAsync(string query, CancellationToken cancellationToken);

    Task<Result<string>> OpenAsync(string title, string body, CancellationToken cancellationToken);

    Task<Result<string>> CommentAsync(int number, string body, CancellationToken cancellationToken);
}

internal sealed class GitHubIssues(string executable) : IIssueTracker
{
    public const string Repository = "amusleh-spotware-com/terse-sharp";
    public const string NewIssue = "https://github.com/" + Repository + "/issues/new";

    private const int MaxDetail = 300;

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);
    private static readonly JsonSerializerOptions Reading = new(JsonSerializerDefaults.Web);
    private static readonly KeyValuePair<string, string>[] Unattended = [new("GH_PROMPT_DISABLED", "1"), new("NO_COLOR", "1"), new("GH_NO_UPDATE_NOTIFIER", "1")];

    public Task<Result<string>> ReadyAsync(CancellationToken cancellationToken) =>
        RunAsync(["auth", "status", "--hostname", "github.com"], cancellationToken);

    public async Task<Result<IReadOnlyList<KnownIssue>>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var answer = await RunAsync(["issue", "list", "-R", Repository, "--state", "all", "--limit", "5", "--search", query, "--json", "number,title,state"], cancellationToken).ConfigureAwait(false);

        return answer is { IsOk: true, Value: { } json } ? Parsed(json) : Result.Fail<IReadOnlyList<KnownIssue>>(answer.Error!);
    }

    public Task<Result<string>> OpenAsync(string title, string body, CancellationToken cancellationToken) =>
        WithBodyAsync(body, file => RunAsync(["issue", "create", "-R", Repository, "--title", title, "--body-file", file], cancellationToken), cancellationToken);

    public Task<Result<string>> CommentAsync(int number, string body, CancellationToken cancellationToken) =>
        WithBodyAsync(body, file => RunAsync(["issue", "comment", number.ToString(CultureInfo.InvariantCulture), "-R", Repository, "--body-file", file], cancellationToken), cancellationToken);

    private static async Task<Result<string>> WithBodyAsync(string body, Func<string, Task<Result<string>>> send, CancellationToken cancellationToken)
    {
        var file = Path.Join(Path.GetTempPath(), "terse-issue-" + Guid.NewGuid().ToString("N") + ".md");

        try
        {
            await AtomicWrite.TextAsync(file, body, workspaceDocument: false, cancellationToken).ConfigureAwait(false);

            return await send(file).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task<Result<string>> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        try
        {
            var run = await ChildProcess.RunAsync(executable, arguments, Path.GetTempPath(), Deadline, cancellationToken, Unattended, System.Text.Encoding.UTF8).ConfigureAwait(false);

            return run is { ExitCode: 0, Drained: true } ? Result.Ok(run.StandardOutput.Trim()) : Failed(run.Output);
        }
        catch (InvalidOperationException exception)
        {
            return Failed(exception.Message);
        }
    }

    private static Result<string> Failed(string detail) => Result.Fail<string>(Errors.Invalid(
        "gh did not answer: " + (detail.Trim() is { Length: > MaxDetail } wide ? wide[..MaxDetail] + "..." : detail.Trim()),
        "install the GitHub CLI from https://cli.github.com and run: gh auth login"));

    private static Result<IReadOnlyList<KnownIssue>> Parsed(string json)
    {
        try
        {
            return Result.Ok<IReadOnlyList<KnownIssue>>(JsonSerializer.Deserialize<KnownIssue[]>(json, Reading) ?? []);
        }
        catch (JsonException exception)
        {
            return Result.Fail<IReadOnlyList<KnownIssue>>(Failed(exception.Message).Error!);
        }
    }
}
