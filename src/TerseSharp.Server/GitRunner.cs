using System.Diagnostics;

namespace TerseSharp.Server;

internal static class GitRunner
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private static readonly SemaphoreSlim Children = new(Math.Clamp(Environment.ProcessorCount, 2, 8));

    public static async Task<Result<string>> ReadAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        (await ReadQueuedAsync(workingDirectory, arguments, cancellationToken).ConfigureAwait(false)).Answer;

    public static async Task<GitRead> ReadQueuedAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();

        if (!await SlotAsync(cancellationToken).ConfigureAwait(false))
        {
            var cancelled = Stopwatch.GetElapsedTime(started);

            return new GitRead(QueueCancelled, cancelled, cancelled);
        }

        var waited = Stopwatch.GetElapsedTime(started);

        try
        {
            var run = await GitCollision.RetriedAsync(() => ChildProcess.RunAsync("git", arguments, workingDirectory, Deadline, cancellationToken, Unattended, Utf8)).ConfigureAwait(false);

            return new GitRead(Answer(run), waited, Stopwatch.GetElapsedTime(started));
        }
        finally
        {
            Children.Release();
        }
    }

    private static async Task<bool> SlotAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Children.WaitAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static Result<string> QueueCancelled => Result.Fail<string>(Errors.Cancelled("the request was cancelled while it waited for a git slot, before any git process started", "re-issue the same call - the arguments were fine, and nothing about the repository is known to be wrong"));

    internal static Result<string> Answer(ProcessRun run) => run switch
    {
        { TimedOut: true } => Result.Fail<string>(Errors.Timeout("git did not answer within 60 s and was killed - the arguments were valid, the walk was too long", "narrow the walk, not the argument: path= limits it to one path and baseRef= to a range such as HEAD~200..HEAD; a history contains= pickaxe diffs every commit it visits, so it needs both")),
        { Stopped: true } => Result.Fail<string>(Errors.Cancelled("the request was cancelled before git answered, and the process tree was killed", "re-issue the same call - the arguments were fine, and nothing about the repository is known to be wrong")),
        { Drained: false } => Result.Fail<string>(Errors.Incomplete("git exited but its output stream stayed open, so what was read is incomplete", "the arguments were fine: retry the same call, and if it repeats narrow it with path= or run the command yourself - answering from a partial stream would be a wrong answer, not a short one")),
        { ExitCode: 0 } => Result.Ok(run.StandardOutput),
        _ when GitCollision.IsShortRead(run) => Result.Fail<string>(GitCollision.Refusal(Head(run.StandardError))),
        _ => Result.Fail<string>(Errors.Invalid(
            "git exited " + run.ExitCode.ToString(CultureInfo.InvariantCulture) + ": " + Head(run.StandardError),
            "check that this workspace is a git repository and that baseRef names a commit that exists")),
    };

    private static readonly System.Text.UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private static string Head(string output)
    {
        var trimmed = output.Trim();

        return trimmed.Length <= 300 ? trimmed : trimmed[..300] + "...";
    }

    public static async Task<Result<string>> ShowAsync(
            string workingDirectory,
            string reference,
            string relativePath,
            CancellationToken cancellationToken) =>
            (await GitMemo.ReadAsync(new(workingDirectory, ["show", "--end-of-options", reference + ":./" + relativePath.Replace('\\', '/')]) { Reference = reference, ReadsIndex = true }, cancellationToken).ConfigureAwait(false)).Answer;

    private static readonly KeyValuePair<string, string>[] Unattended = [new("GIT_TERMINAL_PROMPT", "0"), new("GIT_ASKPASS", string.Empty), new("GCM_INTERACTIVE", "never")];
}

internal readonly record struct GitRead(Result<string> Answer, TimeSpan Queued, TimeSpan Elapsed);
