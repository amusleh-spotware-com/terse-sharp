using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal static class CallTarget
{
    private const string SearchedFolder = "root";
    private const string File = "path";

    private static readonly string[] Batches = ["paths", "files", "edits"];

    public static string Directory(IDictionary<string, JsonElement> arguments, string answering) =>
        Named(arguments).FirstOrDefault(path => Path.IsPathFullyQualified(path)) is { } named && !PathBoundary.Contains(answering, named) && RepositoryIdentity.IsInCheckout(named)
            ? named
            : answering;

    private static IEnumerable<string> Named(IDictionary<string, JsonElement> arguments) =>
        Texts(arguments, SearchedFolder).Concat(Texts(arguments, File)).Concat(Batches.SelectMany(name => Texts(arguments, name)));

    private static IEnumerable<string> Texts(IDictionary<string, JsonElement> arguments, string name) => arguments.TryGetValue(name, out var value) ? Texts(value) : [];

    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString() ?? string.Empty],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        JsonValueKind.Object when value.TryGetProperty(File, out var path) => Texts(path),
        _ => [],
    };
}
