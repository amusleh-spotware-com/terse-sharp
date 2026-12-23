using System.Text.Json.Nodes;

namespace TerseSharp.Server;

internal static class ReadPair
{
    private const string DirectoryName = "batch-read";

    private static readonly RunCall Broken = new(string.Empty, string.Empty, string.Empty, 0);

    internal static async Task<bool> DueAsync(string home, JsonObject root, bool eligible, CancellationToken cancellationToken)
    {
        if (BatchNudge.Usable(BatchNudge.Text(root["session_id"])) is not { } session)
            return false;

        var folder = Path.Join(home, ".terse", DirectoryName);
        var path = Path.Join(folder, FolderRuleLedger.FileName(session));
        var before = await BatchRunStore.ReadAsync(path, cancellationToken).ConfigureAwait(false) ?? Broken;
        var now = eligible ? Read(BatchNudge.Single(root)) : Broken;

        if (before.Tool.Length is 0 && now.Tool.Length is 0)
            return false;

        var paired = before.Tool.Length > 0 && now.Tool.Length > 0 && !ShellRun.Follows(before, now);
        var pairs = before.Count + (paired ? 1 : 0);

        await BatchRunStore.StoreAsync(folder, path, now with { Count = pairs }, cancellationToken).ConfigureAwait(false);

        return paired && int.IsPow2(pairs);
    }

    private static RunCall Read(JsonObject? call) => call is null
        ? Broken
        : new(BatchPayload.Tool(call), ShellRun.Bounded(BatchPayload.Input(call)), string.Empty, 0, ShellRun.Bounded(ShellRun.Answer(call["tool_response"] ?? call["output"])));
}
