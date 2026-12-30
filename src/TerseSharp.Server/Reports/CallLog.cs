using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server.Reports;

internal sealed record LoggedCall(DateTimeOffset At, string Version, string Tool, string Outcome, long Milliseconds, double Exact = 0, long AllocatedKb = 0);

internal static class CallLog
{
    public const string Variable = "TERSE_CALL_LOG";

    private const string Pattern = "*.jsonl";

    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static int pruned;

    public static bool Enabled(string? value) => value is not "0";

    public static string Folder(string home) => Path.Join(home, ".terse", "calls");

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter(string home) => next => async (request, cancellationToken) =>
    {
        var allocated = GC.GetTotalAllocatedBytes();
        var started = Stopwatch.GetTimestamp();
        var result = await next(request, cancellationToken).ConfigureAwait(false);
        var elapsed = Stopwatch.GetElapsedTime(started);
        var spent = GC.GetTotalAllocatedBytes() - allocated;
        var answer = result.Content is [TextContentBlock { Text: var text }, ..] ? text : string.Empty;

        await AppendAsync(home, new(
            DateTimeOffset.UtcNow,
            UpdateSettings.Version(),
            CallOutcome.Tool(request.Params?.Name),
            CallOutcome.Parse(answer),
            (long)elapsed.TotalMilliseconds,
            Math.Round(elapsed.TotalMilliseconds, 3),
            spent / 1024)).ConfigureAwait(false);

        return result;
    };

    internal static async Task AppendAsync(string home, LoggedCall call)
    {
        await Gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);

        try
        {
            var folder = Directory.CreateDirectory(Folder(home));

            if (Interlocked.Exchange(ref pruned, 1) is 0)
                Prune(folder, DateTime.UtcNow);

            await File.AppendAllTextAsync(PathOf(folder.FullName, call.At), JsonSerializer.Serialize(call) + "\n", CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("terse call log failed: " + exception.Message).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task<IReadOnlyList<LoggedCall>> ReadAsync(string home, DateTimeOffset since, CancellationToken cancellationToken)
    {
        List<LoggedCall> calls = [];
        var folder = new DirectoryInfo(Folder(home));

        foreach (var file in folder.Exists ? folder.EnumerateFiles(Pattern).Where(file => file.LastWriteTimeUtc >= since) : [])
            await CollectAsync(file.FullName, since, calls, cancellationToken).ConfigureAwait(false);

        return calls;
    }

    internal static void Prune(DirectoryInfo folder, DateTime now)
    {
        foreach (var stale in folder.EnumerateFiles(Pattern).Where(file => now - file.LastWriteTimeUtc > Retention))
            stale.Delete();
    }

    private static string PathOf(string folder, DateTimeOffset at) =>
        Path.Join(folder, string.Create(CultureInfo.InvariantCulture, $"{at:yyyyMMdd}-{Environment.ProcessId}.jsonl"));

    private static async Task CollectAsync(string path, DateTimeOffset since, List<LoggedCall> calls, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var line in ReadLinesAsync(path, cancellationToken).ConfigureAwait(false))
            {
                if (Parsed(line) is { } call && call.At >= since)
                    calls.Add(call);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync(("terse call log not read: " + exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async IAsyncEnumerable<string> ReadLinesAsync(string path, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan));

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            yield return line;
    }

    private static LoggedCall? Parsed(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<LoggedCall>(line) is { Tool: not null, Outcome: not null, Version: not null } call ? call : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
