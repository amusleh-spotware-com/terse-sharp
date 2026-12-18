using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

internal static class BatchRunStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(2);

    internal static async Task<RunCall?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return Parsed(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static async Task StoreAsync(string folder, string path, RunCall? next, CancellationToken cancellationToken)
    {
        try
        {
            if (next is not { } call)
            {
                File.Delete(path);

                return;
            }

            TryPrune(Directory.CreateDirectory(folder));
            await File.WriteAllTextAsync(path, Stored(call), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static RunCall? Parsed(string text)
    {
        try
        {
            var stored = JsonElement.Parse(text);

            return Field(stored, "tool") is { } tool && stored.TryGetProperty("count", out var count) && count.TryGetInt32(out var runs)
                ? new RunCall(tool, Field(stored, "value") ?? string.Empty, Field(stored, "mode") ?? string.Empty, runs, Field(stored, "answer") ?? string.Empty)
                : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Field(JsonElement stored, string name) =>
        stored.TryGetProperty(name, out var field) && field.ValueKind is JsonValueKind.String ? field.GetString() : null;

    private static void TryPrune(DirectoryInfo folder)
    {
        try
        {
            foreach (var stale in folder.EnumerateFiles().Where(file => DateTime.UtcNow - file.LastWriteTimeUtc > Retention))
                stale.Delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Stored(RunCall call) => new JsonObject
    {
        ["tool"] = call.Tool,
        ["value"] = call.Value,
        ["mode"] = call.Mode,
        ["count"] = call.Count,
        ["answer"] = call.Answer,
    }.ToJsonString();
}
