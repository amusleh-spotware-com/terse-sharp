using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

public static class ClientRegistrar
{
    internal const string ServerName = "terse-sharp";
    private const string ClaudeCode = "claude-code";

    private const string TerseCalls = "mcp__.*[Tt]erse.*";

    private const string Compaction = "compact";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<ClientTarget> Known() =>
    [
        new(ClaudeCode, Path.Combine(ClaudeConfigDirectory() ?? Home(), ".claude.json")),
        new("cursor", Path.Combine(Home(), ".cursor", "mcp.json")),
        new("vscode", Path.Combine(Home(), ".vscode", "mcp.json")),
        new("windsurf", Path.Combine(Home(), ".codeium", "windsurf", "mcp_config.json")),
    ];

    public static async Task<string> Register(string? client, string? workspace)
    {
        var lines = new List<string>();

        foreach (var target in Select(client))
            lines.Add(await Apply(target, workspace).ConfigureAwait(false));

        return Joined([.. lines]);
    }

    public static async Task<string> InstallSkill()
    {
        var skills = Skills();

        foreach (var skill in skills)
            await AtomicWrite.TextAsync(skill.Path, skill.Text, workspaceDocument: false).ConfigureAwait(false);

        return string.Join('\n', skills.Select(static skill => "installed skill -> " + skill.Path));
    }

    public static async Task<string> InstallConfig(CancellationToken cancellationToken = default)
    {
        var target = ConfigPath();
        var existing = File.Exists(target)
            ? await File.ReadAllTextAsync(target, cancellationToken).ConfigureAwait(false)
            : null;

        var text = existing is null ? PolicyDocument.Render() : PolicyDocument.TopUp(existing);

        if (text is null)
            return "policy config already current -> " + target;

        await AtomicWrite.TextAsync(target, text, workspaceDocument: false, cancellationToken).ConfigureAwait(false);

        return (existing is null ? "installed policy config -> " : "added the new policy rules -> ") + target;
    }

    internal static async Task<string?> TopUpConfigAsync(CancellationToken cancellationToken)
    {
        var target = ConfigPath();

        if (!File.Exists(target))
            return null;

        var text = PolicyDocument.TopUp(await File.ReadAllTextAsync(target, cancellationToken).ConfigureAwait(false));

        if (text is null)
            return null;

        await AtomicWrite.TextAsync(target, text, workspaceDocument: false, cancellationToken).ConfigureAwait(false);

        return "added the new policy rules -> " + target;
    }

    internal static string ConfigPath() => Path.Combine(Home(), TerseConfigFile.FileName);

    public static async Task<string> InstallGuard()
    {
        var target = SettingsPath();

        await SaveAsync(target, Guarded(Settings(target), FolderRules.Enabled())).ConfigureAwait(false);

        return "installed guard -> " + target;
    }

    private static JsonNode? Without(JsonNode? entry)
    {
        if (entry is not JsonObject matcher || matcher["hooks"] is not JsonArray hooks)
            return entry?.DeepClone();

        var others = hooks.Where(hook => !IsGuard(hook)).Select(hook => hook!.DeepClone()).ToArray();

        if (others.Length == hooks.Count)
            return matcher.DeepClone();

        if (others.Length is 0)
            return null;

        var clone = matcher.DeepClone();

        clone["hooks"] = new JsonArray(others);

        return clone;
    }

    private static bool IsGuard(JsonNode? hook) =>
        hook is JsonObject declared
        && declared["command"] is JsonValue value
        && value.TryGetValue<string>(out var command)
        && command.Contains("terse guard", StringComparison.Ordinal);

    private static JsonObject GuardEntry() => new()
    {
        ["matcher"] = "Read|Write|Edit|MultiEdit|NotebookEdit|Grep|Glob|Bash|PowerShell",
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = "terse guard",
        }),
    };

    private static JsonObject Hooks(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks)
            root["hooks"] = hooks = [];

        return hooks;
    }

    public static async Task<string> Unregister(string? client)
    {
        var targets = Select(client);
        var lines = new List<string>(targets.Length + 1);

        foreach (var target in targets)
            lines.Add(await Remove(target).ConfigureAwait(false));

        if (targets.Any(target => target.Name is ClaudeCode) && await RemoveGuard().ConfigureAwait(false) is { } guard)
            lines.Add(guard);

        return Joined([.. lines]);
    }

    public static ClientConfigState State(ClientTarget target)
    {
        if (!File.Exists(target.ConfigPath))
            return ClientConfigState.NotFound;

        return Parse(target.ConfigPath) switch
        {
            null => ClientConfigState.Invalid,
            var root when root["mcpServers"] is JsonObject servers && servers.ContainsKey(ServerName) => ClientConfigState.Registered,
            _ => ClientConfigState.NotRegistered,
        };
    }

    private static ClientTarget[] Select(string? client) =>
        string.IsNullOrWhiteSpace(client)
            ? [.. Known().Where(Detected)]
            : [.. Known().Where(target => target.Name.Equals(client, StringComparison.OrdinalIgnoreCase))];

    private static bool Detected(ClientTarget target) =>
        (target.Name is ClaudeCode && ClaudeConfigDirectory() is not null)
        || File.Exists(target.ConfigPath)
        || Directory.Exists(Path.GetDirectoryName(target.ConfigPath));

    private static string Joined(string[] lines) =>
        lines.Length is 0 ? "no MCP clients matched" : string.Join("\n", lines);

    private static async Task<string> Apply(ClientTarget target, string? workspace)
    {
        if (State(target) is ClientConfigState.Invalid)
            return Skipped(target, "not valid JSON");

        var root = Load(target.ConfigPath);
        var servers = Servers(root);

        servers[ServerName] = Entry(workspace);

        await SaveAsync(target.ConfigPath, root).ConfigureAwait(false);

        return "registered " + target.Name + " -> " + target.ConfigPath;
    }
    private static async Task<string> Remove(ClientTarget target)
    {
        if (State(target) is ClientConfigState.Invalid)
            return Skipped(target, "not valid JSON");

        if (!File.Exists(target.ConfigPath))
            return Skipped(target, "no config");

        var root = Load(target.ConfigPath);

        if (root["mcpServers"] is not JsonObject servers || !servers.Remove(ServerName))
            return Skipped(target, "not registered");

        await SaveAsync(target.ConfigPath, root).ConfigureAwait(false);

        return "removed from " + target.Name;
    }

    private static async Task<string?> RemoveGuard()
    {
        var path = SettingsPath();

        if (!File.Exists(path))
            return null;

        if (Parse(path) is not { } root)
            return "skipped guard (not a JSON object: " + path + ")";

        if (Unguarded(root) is not { } updated)
            return null;

        await SaveAsync(path, updated).ConfigureAwait(false);

        return "removed guard from " + path;
    }

    private static JsonObject? Unguarded(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks || !hooks.Any(pair => pair.Value is JsonArray matchers && matchers.Any(HoldsGuard)))
            return null;

        var updated = (JsonObject)root.DeepClone();
        var cleaned = new JsonObject();

        foreach (var (name, value) in hooks)
        {
            if (Stripped(value) is { } kept)
                cleaned[name] = kept;
        }

        updated["hooks"] = cleaned;

        return updated;
    }

    private static JsonNode? Stripped(JsonNode? value)
    {
        if (value is not JsonArray matchers)
            return value?.DeepClone();

        var kept = matchers.Select(Without).OfType<JsonNode>().ToArray();

        return kept.Length is 0 && matchers.Count > 0 ? null : new JsonArray(kept);
    }

    private static bool HoldsGuard(JsonNode? entry) =>
        entry is JsonObject matcher && matcher["hooks"] is JsonArray declared && declared.Any(IsGuard);
    private static string Skipped(ClientTarget target, string reason) =>
        "skipped " + target.Name + " (" + reason + ": " + target.ConfigPath + ")";

    private static JsonObject Entry(string? workspace)
    {
        var arguments = new JsonArray("serve");

        if (!string.IsNullOrWhiteSpace(workspace))
        {
            arguments.Add("--workspace");
            arguments.Add(workspace);
        }

        return new JsonObject { ["command"] = "terse", ["args"] = arguments };
    }

    private static JsonObject Servers(JsonObject root)
    {
        if (root["mcpServers"] is JsonObject existing)
            return existing;

        var created = new JsonObject();

        root["mcpServers"] = created;

        return created;
    }

    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "terse install reads the client settings file once from a synchronous CLI command, outside the request path.")]
    private static JsonObject Load(string path) =>
        File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject parsed ? parsed : [];

    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "terse install reads the client settings file once from a synchronous CLI command, outside the request path.")]
    private static JsonObject? Parse(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task SaveAsync(string path, JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await AtomicWrite.TextAsync(path, root.ToJsonString(Indented), workspaceDocument: false).ConfigureAwait(false);
    }

    internal static string Home() => TerseConfigFile.Home();

    private static string ClaudeSkillsDirectory() =>
        Path.Combine(ClaudeConfigDirectory() ?? Path.Combine(Home(), ".claude"), "skills");

    private static string? ClaudeConfigDirectory() =>
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")?.Trim() is { Length: > 0 } directory
            ? Path.GetFullPath(directory)
            : null;

    private static string SkillPath(string name) => Path.Combine(ClaudeSkillsDirectory(), name, "SKILL.md");

    private static ShippedSkill[] Skills() =>
    [
        new(SkillPath(ServerName), SkillAsset.Read()),
        new(SkillPath(ReportSkill), SkillAsset.ReadReport()),
        new(SkillPath(PolicySkill), SkillAsset.ReadPolicy()),
    ];

    internal static string[] SessionFolders() =>
    [
        Path.Combine(Home(), ".claude", "projects"),
        .. ClaudeConfigDirectory() is { } directory ? (string[])[Path.Combine(directory, "projects")] : [],
    ];

    private static string SettingsPath() =>
        Path.Combine(ClaudeConfigDirectory() ?? Path.Combine(Home(), ".claude"), "settings.json");

    internal static JsonObject Guarded(JsonObject root, bool folderRules)
    {
        var updated = (JsonObject)root.DeepClone();
        var hooks = Hooks(updated);

        hooks["PreToolUse"] = Appended(hooks["PreToolUse"] as JsonArray, [GuardEntry(), .. FolderRulesEntries(TerseWriters(), folderRules)]);
        hooks["PostToolUse"] = Appended(hooks["PostToolUse"] as JsonArray, FolderRulesEntries(TerseCalls, folderRules));
        hooks["PostToolBatch"] = Appended(hooks["PostToolBatch"] as JsonArray, BatchEntries(folderRules));
        hooks["SessionStart"] = Appended(hooks["SessionStart"] as JsonArray, FolderRulesEntries(Compaction, folderRules));

        return updated;
    }

    private static JsonObject BatchEntry() => new()
    {
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = "terse guard --post-batch",
        }),
    };

    private static JsonObject Settings(string path) => (File.Exists(path) ? Parse(path) : null) ?? [];

    private static async Task<string?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool GuardPresent(JsonObject? root) =>
        root?["hooks"] is JsonObject hooks
        && hooks["PreToolUse"] is JsonArray matchers
        && matchers.OfType<JsonObject>().Any(entry => entry["hooks"] is JsonArray declared && declared.Any(IsGuard));

    private static bool GuardIsCurrent(JsonObject? root) =>
        root is not null
        && string.Equals(root.ToJsonString(Indented), Guarded(root, FolderRules.Enabled()).ToJsonString(Indented), StringComparison.Ordinal);

    private static async Task<bool> SkillsAreCurrentAsync(CancellationToken cancellationToken)
    {
        foreach (var skill in Skills())
        {
            if (!string.Equals(await ReadAsync(skill.Path, cancellationToken).ConfigureAwait(false), skill.Text, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private const string ReportSkill = "terse-report";
    private const string PolicySkill = "terse-policy";

    private static readonly FileMemo<AssetState> Assets = new();

    public static Task<AssetState> AssetsAsync(CancellationToken cancellationToken) => Assets.ReadAsync(
        [SettingsPath(), SkillPath(ServerName), SkillPath(ReportSkill), SkillPath(PolicySkill)],
        FolderRules.Enabled() ? nameof(FolderRules) : string.Empty,
        () => ReadAssetsAsync(cancellationToken));

    private static async Task<AssetState> ReadAssetsAsync(CancellationToken cancellationToken)
    {
        var settings = SettingsPath();
        var root = File.Exists(settings) ? await ParseAsync(settings, cancellationToken).ConfigureAwait(false) : null;
        var installed = File.Exists(SkillPath(ServerName));

        return new AssetState(
            installed,
            installed && await SkillsAreCurrentAsync(cancellationToken).ConfigureAwait(false),
            GuardPresent(root),
            GuardIsCurrent(root));
    }

    private static async Task<string?> RewriteAsync(AssetState state, CancellationToken cancellationToken)
    {
        var refreshed = new List<string>(3);

        if (state is { SkillInstalled: true, SkillCurrent: false })
            refreshed.Add(await InstallSkill().ConfigureAwait(false));

        if (state is { GuardInstalled: true, GuardCurrent: false })
            refreshed.Add(await InstallGuard().ConfigureAwait(false));

        if (await TopUpConfigAsync(cancellationToken).ConfigureAwait(false) is { } topped)
            refreshed.Add(topped);

        return refreshed.Count is 0 ? null : string.Join("\n", refreshed);
    }

    public static async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var state = await AssetsAsync(cancellationToken).ConfigureAwait(false);

            AssetBanner.Publish(await ProjectGuard.WithAsync(state, Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false));

            return await RewriteAsync(state, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    public static async Task<AssetState?> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await AssetsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private static JsonArray Appended(JsonArray? existing, params ReadOnlySpan<JsonObject> entries) =>
        [.. existing?.Select(Without).OfType<JsonNode>() ?? [], .. entries];

    private static JsonObject FolderRulesEntry(string matcher) => new()
    {
        ["matcher"] = matcher,
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = "terse guard --folder-rules",
        }),
    };

    private static string TerseWriters() => TerseCalls + "__(" + string.Join('|', FolderRules.Writers.Order(StringComparer.Ordinal)) + ")";

    private static JsonObject[] FolderRulesEntries(string matcher, bool enabled) => enabled ? [FolderRulesEntry(matcher)] : [];

    private static JsonObject[] BatchEntries(bool enabled) => enabled ? [BatchEntry()] : [];

    private static async Task<JsonObject?> ParseAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record ClientTarget(string Name, string ConfigPath);

internal readonly record struct ShippedSkill(string Path, string Text);

public enum ClientConfigState
{
    NotFound,
    Invalid,
    NotRegistered,
    Registered,
}
