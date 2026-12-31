using System.Collections.Frozen;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal sealed class DashboardApi(string home, TimeProvider clock) : IDisposable
{
    private const string Get = "GET";
    private const string Post = "POST";

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

    private readonly UsageIndex index = new(home);
    private readonly SettingsWatch settings = new(home);

    public void Dispose() => index.Dispose();

    public Task<ApiAnswer> AnswerAsync(ApiRequest request, CancellationToken cancellationToken) => (request.Method, request.Path) switch
    {
        (Get, "/api/changes") => ChangesAsync(request, cancellationToken),
        (Get, "/api/overview") => OverviewAsync(request, cancellationToken),
        (Get, "/api/calls") => CallsAsync(request, cancellationToken),
        (Get, "/api/call") => DetailAsync(request, cancellationToken),
        (Get, "/api/sessions") => SessionsAsync(request, cancellationToken),
        (Get, "/api/repositories") => RepositoriesAsync(request, cancellationToken),
        (Get, "/api/repository") => RepositoryAsync(request, cancellationToken),
        (Get, "/api/protection") => ReportedAsync(all => ApiAnswer.Success(UsageReports.Protection(all, request.Usage(clock)), DashboardJson.Default.ProtectionReport), cancellationToken),
        (Get, "/api/settings") => SettingsAsync(cancellationToken),
        (Post, "/api/settings") => SavedAsync(request, cancellationToken),
        (Post, "/api/clear") => ClearedAsync(request, cancellationToken),
        _ => Task.FromResult(ApiAnswer.Fault(404, "no such endpoint")),
    };

    public async Task LimitAsync(CancellationToken cancellationToken) =>
        EventStorage.Limited(home, await settings.CurrentAsync(cancellationToken).ConfigureAwait(false), clock.GetUtcNow());

    private async Task<ApiAnswer> RepositoriesAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);
        var query = request.Usage(clock) with { Repository = null };
        var list = new RepositoryList(ReportParts.Repositories(query.Current(all), query))
        {
            RecordedSince = query.RecordedSince(all),
            Memory = await MemoryReports.ReadAsync(home, all, cancellationToken).ConfigureAwait(false),
        };

        return ApiAnswer.Success(list, DashboardJson.Default.RepositoryList);
    }

    private async Task<ApiAnswer> ReportedAsync(Func<UsageSnapshot, ApiAnswer> report, CancellationToken cancellationToken) =>
        report(await index.RefreshedAsync(cancellationToken).ConfigureAwait(false));

    private async Task<ApiAnswer> ChangesAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var seen = new ChangeNotice(request.Whole("after"), request.Text("recording") is "true");
        var started = clock.GetTimestamp();

        while (true)
        {
            var snapshot = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);
            var now = new ChangeNotice(snapshot.Version, (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).Enabled);

            if (now != seen || clock.GetElapsedTime(started) > LongestWait)
                return ApiAnswer.Success(now, DashboardJson.Default.ChangeNotice);

            await Task.Delay(Step, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ApiAnswer> OverviewAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var chosen = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);
        var report = UsageReports.Overview(all, request.Usage(clock) with { SecondsPerTurn = chosen.SecondsPerTurn }) with
        {
            PricePerMillion = chosen.PricePerMillion,
            Memory = await MemoryReports.ReadAsync(home, all, cancellationToken).ConfigureAwait(false),
        };

        return ApiAnswer.Success(report, DashboardJson.Default.OverviewReport);
    }

    private async Task<ApiAnswer> CallsAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);

        return ApiAnswer.Success(UsageReports.Calls(all, await TimedAsync(request, cancellationToken).ConfigureAwait(false), request.Filter()), DashboardJson.Default.CallPage);
    }

    private async Task<UsageQuery> TimedAsync(ApiRequest request, CancellationToken cancellationToken) =>
        request.Usage(clock) with { SecondsPerTurn = (await settings.CurrentAsync(cancellationToken).ConfigureAwait(false)).SecondsPerTurn };

    private async Task<ApiAnswer> DetailAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var id = request.Whole("id");
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);

        return all.Calls.FirstOrDefault(entry => entry.Id == id) is { } entry && await UsageIndex.WholeAsync(entry.Line, cancellationToken).ConfigureAwait(false) is { } whole
            ? ApiAnswer.Success(UsageReports.Detail(entry, whole, await TimedAsync(request, cancellationToken).ConfigureAwait(false)), DashboardJson.Default.CallDetail)
            : ApiAnswer.Fault(404, "this call is no longer stored");
    }

    private async Task<ApiAnswer> SessionsAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);
        var roll = await ServerRecords.ReadAllAsync(home, cancellationToken).ConfigureAwait(false);
        var live = roll.Live.Select(UsageRecorder.SessionOf).ToFrozenSet(StringComparer.Ordinal);

        return ApiAnswer.Success(UsageReports.Sessions(all, request.Usage(clock), live), DashboardJson.Default.SessionList);
    }

    private async Task<ApiAnswer> RepositoryAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);

        if (await RepositoryReports.DetailAsync(all, request.Usage(clock), cancellationToken).ConfigureAwait(false) is not { } detail)
            return ApiAnswer.Fault(404, "this repository has no recorded activity");

        var memory = await MemoryReports.ReadAsync(home, all, cancellationToken).ConfigureAwait(false);

        return ApiAnswer.Success(detail with { Memory = memory.ShareOf(detail.Repository.Key) }, DashboardJson.Default.RepositoryDetail);
    }

    private async Task<ApiAnswer> SettingsAsync(CancellationToken cancellationToken)
    {
        var all = await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);
        var chosen = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);

        return ApiAnswer.Success(new SettingsReport(chosen, EventStorage.Measured(home, all, clock), UpdateSettings.Version()), DashboardJson.Default.SettingsReport);
    }

    private async Task<ApiAnswer> SavedAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        if (request.Read(DashboardJson.Default.DashboardSettings) is not { } wanted)
            return ApiAnswer.Fault(400, "the settings could not be read");

        if (wanted.Fault() is { } fault)
            return ApiAnswer.Fault(400, fault);

        await SettingsFile.WriteAsync(home, wanted, cancellationToken).ConfigureAwait(false);
        EventStorage.Limited(home, wanted, clock.GetUtcNow());

        return await SettingsAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<ApiAnswer> ClearedAsync(ApiRequest request, CancellationToken cancellationToken)
    {
        if (request.Read(DashboardJson.Default.ClearRequest) is not { } wanted)
            return ApiAnswer.Fault(400, "the request could not be read");

        var result = await EventStorage.ClearedAsync(home, wanted.Repository, cancellationToken).ConfigureAwait(false);

        await index.RefreshedAsync(cancellationToken).ConfigureAwait(false);

        return ApiAnswer.Success(result, DashboardJson.Default.ClearResult);
    }
}
