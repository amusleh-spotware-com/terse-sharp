using System.Text.Json;
using TerseSharp.Core;

namespace TerseSharp.Server;

internal readonly record struct WriteScope(string[]? Folders)
{
    private const string Workspace = "workspace";
    private const string Path = "path";
    private const string Token = "retryWith";

    private static readonly string[] Single = [Path, "toPath", "project", "solution"];
    private static readonly string[] Batches = ["files", "edits"];

    public static WriteScope Everything { get; } = new(null);

    public bool Overlaps(WriteScope other) => Folders is not { } mine
        || other.Folders is not { } theirs
        || mine.Any(folder => theirs.Any(held => PathBoundary.Contains(folder, held) || PathBoundary.Contains(held, folder)));

    public static WriteScope Of(WorkspaceRegistry registry, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.ContainsKey(Token))
            return Everything;

        string[] named = [.. Named(arguments)];
        var resolved = registry.Resolve(Text(arguments, Workspace), named.FirstOrDefault(), semantic: false);

        return resolved.IsOk ? Leased(resolved.Value, named) : Everything;
    }

    private static WriteScope Leased(WorkspaceLease lease, string[] named)
    {
        using (lease)
        {
            string[] folders = [lease.Workspace.Root, .. lease.Workspace.FoldersOutsideTheRoot];

            return named.All(path => !System.IO.Path.IsPathFullyQualified(path) || folders.Any(folder => PathBoundary.Contains(folder, path)))
                ? new(Array.ConvertAll(folders, PathBoundary.RealDirectory))
                : Everything;
        }
    }

    private static IEnumerable<string> Named(IDictionary<string, JsonElement> arguments) => Single
        .Select(name => Text(arguments, name))
        .Concat(Batches.SelectMany(name => arguments.TryGetValue(name, out var batch) && batch.ValueKind is JsonValueKind.Array ? batch.EnumerateArray().Select(PathOf) : []))
        .OfType<string>();

    private static string? PathOf(JsonElement entry) =>
        entry.ValueKind is JsonValueKind.Object && entry.TryGetProperty(Path, out var path) && path.ValueKind is JsonValueKind.String ? path.GetString() : null;

    private static string? Text(IDictionary<string, JsonElement> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
}
