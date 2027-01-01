namespace TerseSharp.Server.Git;

internal readonly record struct GitDerived<T>(Result<T> Answer, GitRead Read);

internal static class GitMemo
{
    private static readonly GitAnswers Answers = new();

    public static async Task<GitRead> ReadAsync(GitQuestion question, CancellationToken cancellationToken) =>
        (await DerivedAsync(question, static text => text, static text => text.Length, cancellationToken).ConfigureAwait(false)).Read;

    public static string? Known(GitQuestion question) =>
        GitPlace.IsPlain && question.Turn() is { } turn ? Answers.Find(question.Key + typeof(string), turn) as string : null;

    public static async Task<GitDerived<T>> DerivedAsync<T>(GitQuestion question, Func<string, T> derive, Func<T, int> weigh, CancellationToken cancellationToken)
        where T : class
    {
        var turn = GitPlace.IsPlain ? question.Turn() : null;
        var key = question.Key + typeof(T);

        if (turn is { } now && Answers.Find(key, now) is T known)
            return new(Result.Ok(known), new(Result.Ok(known as string ?? string.Empty), TimeSpan.Zero, TimeSpan.Zero));

        var proof = turn is { } since ? await GitProof.StartedAsync(question, since, cancellationToken).ConfigureAwait(false) : null;
        var read = await question.RunAsync(cancellationToken).ConfigureAwait(false);

        if (read.Answer is not { IsOk: true, Value: { } text })
            return new(Failed<T>(read.Answer), read);

        var answer = derive(text);

        if (proof is { KnowsConfig: true })
            Keep(key, answer, weigh(answer), text, proof);
        else if (proof is not null)
            _ = Task.Run(() => KeepLateAsync(key, answer, weigh(answer), text, proof), CancellationToken.None);

        return new(Result.Ok(answer), read);
    }

    private static async Task KeepLateAsync(string key, object answer, int weight, string text, GitProof proof)
    {
        try
        {
            if (await proof.WithConfigAsync(CancellationToken.None).ConfigureAwait(false) is { } proven)
                Keep(key, answer, weight, text, proven);
        }
        catch (Exception failure) when (failure is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or ObjectDisposedException)
        {
            Answers.Forget(key);
        }
    }

    private static void Keep(string key, object answer, int weight, string text, GitProof proof)
    {
        if (proof.Closed(text) is { } marks)
            Answers.Keep(key, new(answer, weight, proof.Turn, marks));
    }

    private static Result<T> Failed<T>(Result<string> read) =>
        Result.Fail<T>(read.Error ?? Errors.Incomplete("git answered nothing", "retry the same call"));
}
