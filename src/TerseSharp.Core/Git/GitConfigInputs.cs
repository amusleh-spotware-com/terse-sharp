namespace TerseSharp.Core.Git;

public static class GitConfigInputs
{
    private const string Home = "~/";
    private const string GlobalConfig = "GIT_CONFIG_GLOBAL=";
    private const string GlobalAttributes = "GIT_ATTR_GLOBAL=";

    private static readonly string[] Variables = [GlobalConfig, GlobalAttributes, "GIT_CONFIG_SYSTEM=", "GIT_ATTR_SYSTEM="];

    private static readonly string[] Pointing = ["core.attributesfile", "core.excludesfile"];

    private static readonly string[] Unprovable = ["attr.tree", "log.decorate", "log.showsignature", "extensions.refstorage"];

    public static string[]? Of(GitPlace place, string settings, string variables)
    {
        var known = Known(variables);
        var global = known.FindLast(static variable => variable.StartsWith(GlobalConfig, StringComparison.Ordinal));
        var home = global is null ? null : Path.GetDirectoryName(global[GlobalConfig.Length..]);

        if (home is not { Length: > 0 } || known.Find(static variable => variable.StartsWith(GlobalAttributes, StringComparison.Ordinal)) is not { } attributes)
            return null;

        HashSet<string> files = [with(PathBoundary.Comparer), .. known.Select(static variable => Full(variable[(variable.IndexOf('=', StringComparison.Ordinal) + 1)..])), .. Fixed(place)];

        files.Add(Full(Path.Join(Path.GetDirectoryName(attributes[GlobalAttributes.Length..]), "ignore")));

        foreach (var setting in GitSetting.Parse(settings))
        {
            if (Unprovable.Contains(setting.Key, StringComparer.OrdinalIgnoreCase) || Named(setting, Origin(place, setting), home) is not { } named)
                return null;

            files.UnionWith(named);
        }

        return [.. files];
    }

    private static List<string> Known(string variables)
    {
        List<string> known = [];

        foreach (var line in variables.AsSpan().EnumerateLines())
        {
            foreach (var variable in Variables)
            {
                if (line.StartsWith(variable, StringComparison.Ordinal) && line.Length > variable.Length)
                    known.Add(new string(line));
            }
        }

        return known;
    }

    private static string[] Fixed(GitPlace place) =>
    [
        Path.Join(place.Common, "config"),
        Path.Join(place.Common, "config.worktree"),
        Path.Join(place.Own, "config.worktree"),
        Path.Join(place.Common, "info", "attributes"),
        Path.Join(place.Common, "info", "exclude"),
    ];

    private static string? Origin(GitPlace place, GitSetting setting) => setting.File switch
    {
        { Length: > 0 } file => Full(Path.IsPathRooted(file) ? file : Path.Join(place.Top, file)),
        _ => null,
    };

    private static string[]? Named(GitSetting setting, string? origin, string home)
    {
        string[] own = origin is null ? [] : [origin];
        var isIncluding = Includes(setting.Key);

        if (!isIncluding && !Pointing.Contains(setting.Key, StringComparer.OrdinalIgnoreCase))
            return own;

        return Resolved(setting.Value, isIncluding ? Path.GetDirectoryName(origin) : null, home) is { } file ? [.. own, file] : null;
    }

    private static bool Includes(string key) => key.Equals("include.path", StringComparison.OrdinalIgnoreCase)
        || (key.StartsWith("includeif.", StringComparison.OrdinalIgnoreCase) && key.EndsWith(".path", StringComparison.OrdinalIgnoreCase));

    private static string? Resolved(string value, string? folder, string home) => value switch
    {
        ['~', '/', ..] => Full(Path.Join(home, value.AsSpan(Home.Length))),
        ['~' or '%', ..] or "" => null,
        _ when Path.IsPathFullyQualified(value) => Full(value),
        _ => folder is { Length: > 0 } ? Full(Path.Join(folder, value)) : null,
    };

    private static string Full(string path) => Path.GetFullPath(path);
}
