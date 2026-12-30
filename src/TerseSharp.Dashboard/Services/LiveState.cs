using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Dashboard.Services;

public enum Link
{
    Connecting,
    Live,
    Lost,
    Unauthorized,
}

public sealed class LiveState(ApiClient api)
{
    private const long LongestAge = 60_000;

    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(2);

    private readonly List<Func<Task>> watchers = [];

    private ChangeNotice notice = new(-1, Recording: false);
    private long told = Environment.TickCount64;

    public int Days { get; private set; } = 7;

    public string Repository { get; private set; } = string.Empty;

    public bool Paused { get; private set; }

    public Link Link { get; private set; } = Link.Connecting;

    public bool Recording => notice.Recording;

    private bool IsStale => Link is Link.Live && Environment.TickCount64 - told >= LongestAge;

    public string Scope => $"days={Days}{(Repository.Length > 0 ? "&repo=" + Uri.EscapeDataString(Repository) : string.Empty)}";

    public IDisposable Watch(Func<Task> watcher)
    {
        watchers.Add(watcher);

        return new Subscription(() => watchers.Remove(watcher));
    }

    public Task ShowDaysAsync(int days)
    {
        Days = days;

        return TellAsync();
    }

    public Task ShowRepositoryAsync(string repository)
    {
        Repository = repository;

        return TellAsync();
    }

    public Task PauseAsync(bool paused)
    {
        Paused = paused;

        return paused ? Task.CompletedTask : TellAsync();
    }

    public async Task FollowAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var recording = notice.Recording ? "true" : "false";
            var answer = await api.GetAsync($"api/changes?after={notice.Version}&recording={recording}", DashboardJson.Default.ChangeNotice, cancellationToken);

            await HeardAsync(answer, cancellationToken);
        }
    }

    private async Task HeardAsync(ApiResult<ChangeNotice> answer, CancellationToken cancellationToken)
    {
        var before = (Link, notice);

        Link = answer.Reach switch
        {
            Reach.Answered => Link.Live,
            Reach.Unauthorized => Link.Unauthorized,
            _ => Link.Lost,
        };
        notice = answer.Value ?? notice;

        var changed = before != (Link, notice);
        var isWanted = !Paused || before.Link != Link;

        if (isWanted && (changed || IsStale))
            await TellAsync();

        if (Link is not Link.Live)
            await Task.Delay(Retry, cancellationToken);
    }

    private async Task TellAsync()
    {
        told = Environment.TickCount64;

        foreach (var watcher in watchers.ToArray())
        {
            if (watchers.Contains(watcher))
                await watcher();
        }
    }

    private sealed class Subscription(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
