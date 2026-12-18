using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

public static class AssetBanner
{
    private static readonly string[] StatusTools = ["workspace_status", "load_workspace"];

    private static string? pending;

    private static int delivered;

    public static void Publish(AssetState state) => Interlocked.Exchange(ref pending, Notice(state));

    public static string Appended(string response)
    {
        var notice = Volatile.Read(ref pending);

        return notice is { Length: > 0 } ? response + "\n" + notice : response;
    }

    public static async Task<string> RefreshedAsync(string response, string? root, CancellationToken cancellationToken)
    {
        if (await ClientRegistrar.ProbeAsync(cancellationToken).ConfigureAwait(false) is { } state)
            Publish(await ProjectGuard.WithAsync(state, root, cancellationToken).ConfigureAwait(false));

        Interlocked.Exchange(ref delivered, 1);

        return Appended(response);
    }

    public static string? Notice(AssetState state)
    {
        var missing = new List<string>(2);

        if (!state.GuardInstalled)
            missing.Add("WARNING guard=absent - no 'terse guard' PreToolUse hook in the user settings or the project's .claude/settings*.json, so nothing stops an agent answering with Read, Grep, cat or dotnet build; run: terse install --guard");

        if (!state.SkillInstalled)
            missing.Add("WARNING skill=absent - the agent has no tool guide for this server; run: terse install --skill");

        return missing.Count is 0 ? null : string.Join("\n", missing);
    }

    public static string? FirstAnswerNotice(string tool) => FirstAnswerNotice(tool, Volatile.Read(ref pending), ref delivered);

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter() => next => async (request, cancellationToken) =>
    {
        var result = await next(request, cancellationToken).ConfigureAwait(false);

        if (request.Params is { Name.Length: > 0 } parameters && !CarriesToken(result) && FirstAnswerNotice(parameters.Name) is { } notice)
            TrailingNote.Append(result, notice);

        return result;
    };

    internal static string? FirstAnswerNotice(string tool, string? notice, ref int once) =>
        Array.IndexOf(StatusTools, tool) < 0 && notice is { Length: > 0 } && Interlocked.Exchange(ref once, 1) is 0 ? notice : null;

    public const string Variable = "TERSE_FIRST_NOTICE";

    public static bool FirstNoticeEnabled(string? value) => value is not "0";

    internal static bool CarriesToken(CallToolResult result) =>
        result.Content is [.., TextContentBlock { Text: var text }] && text.Contains("retryWith=", StringComparison.Ordinal);
}
