using System.Collections.Frozen;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Reports;

namespace TerseSharp.Server.Dashboard;

internal sealed class UsageRecorder(string home, WorkspaceRegistry registry, TimeProvider clock)
{
    private const int CallsBetweenLimits = 100;
    private const string CallId = "claudecode/toolUseId";

    private static readonly string Writer = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
    private static readonly FrozenSet<string> Writers = ToolGroups.Declaring("dryRun");
    private static readonly Dictionary<string, JsonElement> NoArguments = [];
    private static readonly JsonSerializerOptions AsSent = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SettingsWatch settings = new(home);
    private readonly string session = SessionOf(ServerPresence.Current());

    private int appended;

    public static string SessionOf(LiveServer server) =>
        string.Create(CultureInfo.InvariantCulture, $"{server.StartedUtc:yyyyMMddHHmmss}-{server.Pid}");

    public McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        (request, cancellationToken) => ServedAsync(next, request, cancellationToken);

    private async ValueTask<CallToolResult> ServedAsync(McpRequestHandler<CallToolRequestParams, CallToolResult> next, RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);

        if (!current.Enabled)
            return await next(request, cancellationToken).ConfigureAwait(false);

        var sent = Sent(request.Params?.Arguments);
        var shell = ShellMeter.Begin();
        var run = RunMeter.Begin();
        var root = RootMeter.Begin();
        var started = clock.GetTimestamp();
        var result = await next(request, cancellationToken).ConfigureAwait(false);
        var served = new Served(CallOutcome.Tool(request.Params?.Name), request.Params?.Arguments ?? NoArguments, Answered(result), clock.GetElapsedTime(started))
        {
            Client = request.Server.ClientInfo?.Name ?? CallOutcome.UnknownTool,
            Sent = sent,
            Shell = shell,
            RepeatedRun = run.Answered,
            CallId = BatchNudge.Text(request.Params?.Meta?[CallId]),
            Answering = root.Answering,
        };

        await KeptAsync(served, current, cancellationToken).ConfigureAwait(false);

        return result;
    }

    internal static string Sent(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is not { Count: > 0 })
            return string.Empty;

        try
        {
            return JsonSerializer.Serialize(arguments, AsSent);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return "{" + string.Join(',', arguments.Select(static argument => "\"" + argument.Key + "\":" + argument.Value.GetRawText())) + "}";
        }
    }

    private static string Answered(CallToolResult result) => result.Content switch
    {
        [TextContentBlock only] => only.Text,
        var blocks => string.Join('\n', blocks.OfType<TextContentBlock>().Select(static block => block.Text)),
    };

    private async Task KeptAsync(Served served, DashboardSettings current, CancellationToken cancellationToken)
    {
        try
        {
            var entry = await DescribedAsync(served, current, cancellationToken).ConfigureAwait(false);

            await EventLog.KeepAsync(home, entry, Writer, cancellationToken).ConfigureAwait(false);

            if (Interlocked.Increment(ref appended) % CallsBetweenLimits is 1)
                EventStorage.Limited(home, current, clock.GetUtcNow());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Console.Error.WriteLineAsync(("terse dashboard event not recorded: " + exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<CallEvent> DescribedAsync(Served served, DashboardSettings current, CancellationToken cancellationToken)
    {
        var root = served.Answering ?? Root(served.Arguments);
        var outcome = CallOutcome.Parse(served.Answer);
        var preview = IsPreview(served.Arguments);
        var isLanded = outcome is CallOutcome.Succeeded && !preview;
        var baseline = outcome is CallOutcome.Succeeded ? Printed(served) : null;
        var reads = outcome is CallOutcome.Succeeded ? await SavingsLedger.ReadAsync(served.Tool, served.Arguments, served.Answer, root, cancellationToken).ConfigureAwait(false) : FileReads.None;
        var repository = await RepositoryIdentity.FindAsync(outcome is nameof(TerseErrorCode.OutOfWorkspace) ? root : CallTarget.Directory(served.Arguments, root), cancellationToken).ConfigureAwait(false);

        return new(clock.GetUtcNow(), repository, session, served.Tool, outcome)
        {
            Client = served.Client,
            Version = UpdateSettings.Version(),
            Milliseconds = Whole(served.Elapsed),
            InputCharacters = served.Sent.Length,
            InputTokens = TextSize.Of(served.Sent).Tokens,
            OutputCharacters = served.Answer.Length,
            OutputTokens = TextSize.Of(served.Answer).Tokens,
            BaselineCharacters = baseline?.Characters,
            BaselineTokens = baseline?.Tokens,
            SurfaceTokens = AdvertisedCost.SurfaceTokens(),
            RepeatedRunMilliseconds = served.RepeatedRun is { } took ? Whole(took) : null,
            RoundTrips = isLanded ? RoundTrips.Avoided(served.Tool, served.Arguments, served.Answer, Held(served.Arguments)) : 0,
            CallId = served.CallId,
            Files = reads.Files,
            Partial = reads.Partial,
            Preview = preview,
            RefusedPart = isLanded && Writers.Contains(served.Tool) ? RefusedParts.Prevented(served.Answer) : null,
            Findings = Writers.Contains(served.Tool) && !preview ? PolicyLines.Read(served.Answer) : [],
            Arguments = Clipped(served.Sent, current.CapturedCharacters),
            Answer = Clipped(served.Answer, current.CapturedCharacters),
        };
    }

    private static TextSize? Printed(Served served) =>
        SavingsLedger.Printed(served.Tool, served.Shell.Shown(RoundTrips.TakesSeveralCommands(served.Tool, served.Arguments)));

    private static RejectedEdit? Held(IDictionary<string, JsonElement> arguments) => Text(arguments, "retryWith") is { Length: > 0 } token ? RejectedEdits.Recall(token) : null;

    private static long Whole(TimeSpan time) => (long)Math.Round(time.TotalMilliseconds, MidpointRounding.AwayFromZero);

    private static bool IsPreview(IDictionary<string, JsonElement> arguments) => arguments.TryGetValue("dryRun", out var preview) && preview.ValueKind is JsonValueKind.True;

    private string Root(IDictionary<string, JsonElement> arguments)
    {
        var directory = Directory.GetCurrentDirectory();
        var resolved = registry.Resolve(Text(arguments, "workspace"), Text(arguments, "path"), semantic: false, directory);

        if (!resolved.IsOk)
            return directory;

        using var lease = resolved.Value;

        return lease.Workspace.Root;
    }

    private static string? Text(IDictionary<string, JsonElement> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    private static string Clipped(string text, int characters) => text.Length <= characters ? text : text[..characters];

    private sealed record Served(string Tool, IDictionary<string, JsonElement> Arguments, string Answer, TimeSpan Elapsed)
    {
        public required string Client { get; init; }

        public required string Sent { get; init; }

        public required ShellMeter Shell { get; init; }

        public required TimeSpan? RepeatedRun { get; init; }

        public required string? CallId { get; init; }

        public required string? Answering { get; init; }
    }
}
