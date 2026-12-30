using System.Collections.Frozen;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal static class RoundTrips
{
    private const int MostPaths = 10;
    private const int MostSymbols = 20;
    private const int MostEdits = 25;
    private const string Path = "path";

    private static readonly TargetBatch Paths = new("paths", MostPaths) { Single = Path };
    private static readonly TargetBatch Symbols = new("symbolIds", MostSymbols) { Single = "symbolId" };
    private static readonly TargetBatch Queries = new("queries", MostPaths) { Single = "query" };
    private static readonly TargetBatch Scopes = new("paths", MostPaths) { Single = "glob" };
    private static readonly TargetBatch Projects = new("projects", MostPaths) { Single = "project" };

    private static readonly FrozenDictionary<string, TargetBatch[]> Counted = new Dictionary<string, TargetBatch[]>(StringComparer.Ordinal)
    {
        ["read_text"] = [Paths],
        ["get_file_outline"] = [Paths],
        ["xaml_validate"] = [Paths],
        ["get_type_outline"] = [Symbols],
        ["get_symbol"] = [Symbols],
        ["get_symbol_source"] = [Symbols],
        ["find_usages"] = [Symbols],
        ["delete_symbol"] = [Symbols],
        ["replace_symbol"] = [new("symbolIds")],
        ["add_member"] = [new("typeSymbolIds")],
        ["search_symbols"] = [Queries],
        ["search_text"] = [Queries, Scopes],
        ["search_regex"] = [Queries, Scopes],
        ["find_files"] = [new("globs", MostPaths) { Single = "glob" }],
        ["build"] = [Projects],
        ["list_tests"] = [Projects],
        ["run_tests"] = [Projects, new("tests", MostPaths) { Single = "test" }],
        ["write_text"] = [new("files", MostEdits)],
        ["edit_text"] = [new("edits", MostEdits, TargetUnit.Entry), new("rows", MostEdits, TargetUnit.Entry)],
        ["resx_set"] = [new("files", Unit: TargetUnit.Line), new("entries", Unit: TargetUnit.Line)],
        ["workspace_status"] = [new("guards", MostPaths) { Single = "guard" }],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static IEnumerable<(string Tool, string Parameter)> Named =>
        Counted.SelectMany(static tool => tool.Value.Select(batch => (tool.Key, batch.Parameter)));

    public static int Avoided(string tool, IDictionary<string, JsonElement> arguments)
    {
        var most = 1;

        foreach (var batch in Counted.GetValueOrDefault(tool, []))
            most = Math.Max(most, batch.Targets(arguments));

        return most - 1;
    }
}
