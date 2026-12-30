using System.Collections.Frozen;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal static class RoundTrips
{
    private const int MostProjects = 10;
    private const int MostSymbols = 20;
    private const int MostFiles = 25;
    private const string Refused = "REFUSED ";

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

    public static int Avoided(string tool, IDictionary<string, JsonElement> arguments, string answer) => Math.Max(0, Answered(tool, arguments, answer) - 1);

    private static int Answered(string tool, IDictionary<string, JsonElement> arguments, string answer)
    {
        if (ByFile.ContainsKey(tool))
            return SavingsLedger.WholeFiles(tool, arguments, answer);

        return ByTarget.TryGetValue(tool, out var batch) ? batch.Targets(arguments) - Refusals(answer) : 0;
    }

    private static int Refusals(ReadOnlySpan<char> answer)
    {
        var refusals = 0;

        foreach (var line in answer.EnumerateLines())
            refusals += line.StartsWith(Refused, StringComparison.Ordinal) ? 1 : 0;

        return refusals;
    }
}
