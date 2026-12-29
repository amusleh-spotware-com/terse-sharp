using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal static class WorkspaceRouting
{
    private const string Hint = "workspace";

    public static async ValueTask<CallToolResult> RoutedAsync(
        WorkspaceRegistry registry,
        McpRequestHandler<CallToolRequestParams, CallToolResult> next,
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        var owned = Owned(registry, request.Params?.Arguments);
        var restored = await RestoredAsync(registry, Text(request.Params?.Arguments, Hint), cancellationToken).ConfigureAwait(false);
        var result = await next(request, cancellationToken).ConfigureAwait(false);

        Append(result, owned);
        Append(result, restored);

        return result;
    }

    private static string? Owned(WorkspaceRegistry registry, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is not { IsReadOnly: false } || Path.IsPathRooted(Text(arguments, "path")))
            return null;

        if (Text(arguments, "retryWith") is not { } token || RejectedEdits.Recall(token) is not { Root: { Length: > 0 } root })
            return null;

        if (registry.Owner(Text(arguments, Hint), root) is not { } owner)
            return null;

        arguments[Hint] = JsonSerializer.SerializeToElement(owner);

        return registry.All().Count > 1 ? "workspace=" + owner + " - the workspace " + token + " was issued in" : null;
    }

    private static async Task<string?> RestoredAsync(WorkspaceRegistry registry, string? hint, CancellationToken cancellationToken)
    {
        if (registry.Evicted(hint) is not { } solution)
            return null;

        try
        {
            return await LoadAdmission.RefusalAsync(registry, solution, cancellationToken).ConfigureAwait(false)
                ?? await registry.RestoredAsync(solution, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return "workspace=" + solution + " was evicted and did not load again - " + exception.GetType().Name + ": " + exception.Message;
        }
    }

    private static string? Text(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    private static void Append(CallToolResult result, string? note)
    {
        if (note is not null && result.Content is [.., TextContentBlock last])
            result.Content[result.Content.Count - 1] = new TextContentBlock { Text = TrailingToken.Appended(last.Text, note) };
    }
}
