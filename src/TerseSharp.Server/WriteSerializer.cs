using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TerseSharp.Core;

namespace TerseSharp.Server;

internal static class WriteSerializer
{
    private const string Undo = "undo_last_change";

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter(WorkspaceRegistry registry) => Filter(registry, new());

    private static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter(WorkspaceRegistry registry, WriteLanes lanes) => next => async (request, cancellationToken) =>
    {
        if (!Writes(request))
            return await next(request, cancellationToken).ConfigureAwait(false);

        var queued = Stopwatch.GetTimestamp();

        using var turn = await lanes.EnterAsync(WriteScope.Of(registry, request.Params?.Arguments), cancellationToken).ConfigureAwait(false);

        SlowCallNote.Queued(Stopwatch.GetElapsedTime(queued));

        return await next(request, cancellationToken).ConfigureAwait(false);
    };

    internal static bool Writes(string? tool, JsonElement? schema, IDictionary<string, JsonElement>? arguments) =>
        tool is Undo || (DeclaresDryRun(schema) && !DryRun(arguments));

    private static bool Writes(RequestContext<CallToolRequestParams> request) =>
        Writes(request.Params?.Name, request.MatchedPrimitive is McpServerTool tool ? tool.ProtocolTool.InputSchema : null, request.Params?.Arguments);

    private static bool DeclaresDryRun(JsonElement? schema) =>
        schema is { } element && element.TryGetProperty("properties", out var properties) && DeclaresDryRun(properties);

    private static bool DeclaresDryRun(JsonElement properties) =>
        properties.ValueKind is JsonValueKind.Object && properties.TryGetProperty("dryRun", out _);

    private static bool DryRun(IDictionary<string, JsonElement>? arguments) =>
        arguments is not null && arguments.TryGetValue("dryRun", out var value) && value.ValueKind is JsonValueKind.True;
}
