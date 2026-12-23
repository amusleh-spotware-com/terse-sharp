using System.Diagnostics;
using System.Runtime.CompilerServices;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal static class SlowCallNote
{
    private const string Variable = "TERSE_CALL_TIMING_MS";

    private static readonly TimeSpan After = SlowCall.Configured(Environment.GetEnvironmentVariable(Variable));
    private static readonly AsyncLocal<StrongBox<TimeSpan>?> Waited = new();

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter => next => async (request, cancellationToken) =>
    {
        var queued = new StrongBox<TimeSpan>();
        var started = Stopwatch.GetTimestamp();

        Waited.Value = queued;

        var result = await next(request, cancellationToken).ConfigureAwait(false);
        var answer = result.Content is [.., TextContentBlock { Text: var text }] ? text : string.Empty;

        if (Stopwatch.GetElapsedTime(started) is var served && served >= After && Describe(served, queued.Value, answer) is { } note)
            TrailingNote.Append(result, note);

        return result;
    };

    public static void Queued(TimeSpan waited)
    {
        if (Waited.Value is { } queued)
            queued.Value = waited;
    }

    internal static string? Describe(TimeSpan served, TimeSpan queued, string answer) =>
        answer.Contains("elapsedMs=", StringComparison.Ordinal) || answer.Contains("retryWith=", StringComparison.Ordinal)
            ? null
            : string.Create(
                CultureInfo.InvariantCulture,
                $"timing callMs={(long)served.TotalMilliseconds} writeQueueMs={(long)queued.TotalMilliseconds} - the server's own time for this call; anything longer was spent outside it, in a hook or a permission prompt");
}
