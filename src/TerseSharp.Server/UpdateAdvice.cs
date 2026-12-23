using System.Text;

namespace TerseSharp.Server;

internal readonly record struct UpdateFacts(string Running, ReleaseVersion? Latest, IReadOnlyList<ServerProcess> Servers, IReadOnlyList<LiveServer> Live, bool LocksFiles);

internal static class UpdateAdvice
{
    private const string Command = "dotnet tool update -g TerseSharp";

    public static async Task<string> AnswerAsync(string home, CancellationToken cancellationToken)
    {
        var latest = UpdateSettings.Requested() is { } request ? await UpdateCheck.RunAsync(request with { Window = TimeSpan.Zero }, cancellationToken).ConfigureAwait(false) : null;

        var live = (await ServerRecords.ReadAllAsync(home, cancellationToken).ConfigureAwait(false)).Live;

        return Describe(new(UpdateSettings.Version(), latest, Running(LingeringServers.Others(), live), live, OperatingSystem.IsWindows()));
    }

    private static ServerProcess[] Running(ServerProcess[] named, List<LiveServer> live) =>
        [.. named, .. live.Where(server => !Array.Exists(named, process => process.Pid == server.Pid)).Select(static server => new ServerProcess(server.Pid, server.StartedUtc))];

    internal static string Describe(UpdateFacts facts)
    {
        var answer = new StringBuilder("installed ").Append(facts.Running).Append(", latest ").Append(facts.Latest?.ToString() ?? "unknown");

        if (ReleaseVersion.TryParse(facts.Running, out var running) && facts.Latest is { } latest && !latest.IsNewerThan(running))
            return answer.Append(" - nothing to update").ToString();

        foreach (var server in facts.Servers.OrderBy(static server => server.StartedUtc))
            answer.Append(CultureInfo.InvariantCulture, $"\nserver pid={server.Pid} since={server.StartedUtc:yyyy-MM-ddTHH:mm}Z{Place(facts.Live, server.Pid)}");

        return answer.Append('\n').Append(Next(facts)).ToString();
    }

    private static string Next(UpdateFacts facts) => (facts.Servers.Count, facts.LocksFiles) switch
    {
        (0, _) => "run: " + Command,
        (_, true) => "Windows locks the files a running server uses, so the update fails while one runs: disconnect terse-sharp in each session above with /mcp, or close it, then run: " + Command,
        _ => "run: " + Command + " - each server above keeps its version until its session reconnects with /mcp",
    };

    private static string Place(IReadOnlyList<LiveServer> live, int pid) =>
        live.FirstOrDefault(server => server.Pid == pid) is { Directory.Length: > 0 } known ? " terse=" + known.Version + " directory=" + known.Directory : string.Empty;
}
