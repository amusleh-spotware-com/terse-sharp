namespace TerseSharp.Core.Git;

public sealed record GitPlace(string Own, string Common, string Top)
{
    private const string Marker = ".git";

    private static readonly string[] Redirections =
    [
        "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES",
        "GIT_NAMESPACE", "GIT_ATTR_SOURCE", "GIT_SHALLOW_FILE", "GIT_GRAFT_FILE", "GIT_REPLACE_REF_BASE", "GIT_CEILING_DIRECTORIES", "GIT_CONFIG_GLOBAL",
    ];

    public static bool IsPlain { get; } = Array.TrueForAll(Redirections, static name => Environment.GetEnvironmentVariable(name) is not { Length: > 0 });

    public string Objects => Path.Join(Common, "objects");

    public string Index => Path.Join(Own, "index");

    public string[] Homes => PathBoundary.Comparer.Equals(Own, Common) ? [Common] : [Own, Common];

    public bool IsSupported => !Directory.Exists(Path.Join(Common, "reftable"))
        && !Directory.Exists(Path.Join(Common, "refs", "replace"))
        && !File.Exists(Path.Join(Objects, "info", "alternates"));

    public bool KeepsModulesOutside(string root) => Path.Join(Own, "modules") is var modules && Directory.Exists(modules) && !PathBoundary.Contains(root, modules);

    public static string? TopOf(string root)
    {
        for (var current = root; current is { Length: > 0 }; current = Path.GetDirectoryName(current))
        {
            if (Path.Exists(Path.Join(current, Marker)))
                return current;
        }

        return null;
    }

    public IEnumerable<string> FoldersAbove(string root)
    {
        for (var current = root; current is { Length: > 0 } && !PathBoundary.Comparer.Equals(current, Top);)
        {
            current = Path.GetDirectoryName(current);

            if (current is { Length: > 0 })
                yield return current;
        }
    }
}
