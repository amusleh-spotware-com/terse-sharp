using System.Collections.Frozen;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal static class RoundTrips
{
    private const int MostProjects = 10;
    private const int MostSymbols = 20;
    private const int MostFiles = 25;

    private static readonly TargetBatch Projects = new("projects", MostProjects) { Single = "project" };

    private static readonly FrozenDictionary<string, string> ByFile = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read_text"] = "paths",
        ["get_file_outline"] = "paths",
        ["get_symbol"] = "symbolIds",
        ["get_symbol_source"] = "symbolIds",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, TargetBatch> ByTarget = new Dictionary<string, TargetBatch>(StringComparer.Ordinal)
    {
        ["delete_symbol"] = new("symbolIds", MostSymbols) { Single = "symbolId" },
        ["replace_symbol"] = new("symbolIds", MostSymbols),
        ["add_member"] = new("typeSymbolIds", MostSymbols),
        ["build"] = Projects,
        ["list_tests"] = Projects,
        ["run_tests"] = Projects,
        ["write_text"] = new("files", MostFiles),
        ["edit_text"] = new("edits", MostFiles, TargetUnit.Entry),
        ["resx_set"] = new("files", MostProjects),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static IEnumerable<(string Tool, string Parameter)> Named =>
        ByFile.Select(static tool => (tool.Key, tool.Value)).Concat(ByTarget.Select(static tool => (tool.Key, tool.Value.Parameter)));

    public static int Avoided(string tool, IDictionary<string, JsonElement> arguments, string answer, RejectedEdit? held = null)
    {
        if (!ByTarget.TryGetValue(tool, out var batch))
            return 0;

        var targets = held is null ? batch.Targets(arguments) : batch.Retried(arguments, held);

        return Math.Max(0, targets.Length - RefusedParts.Count(answer, targets) - 1);
    }

    public static bool TakesSeveralCommands(string tool, IDictionary<string, JsonElement> arguments) =>
        ByTarget.TryGetValue(tool, out var batch) && batch == Projects && batch.Targets(arguments).Length > 1;
}
