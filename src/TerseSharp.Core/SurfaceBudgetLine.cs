using System.Text;

namespace TerseSharp.Core;

internal static class SurfaceBudgetLine
{
    public static string Rendered(IReadOnlyList<DeclaredTool> declared, IReadOnlyDictionary<string, InstalledSchema> installed, Func<string, int> decoration, DeclaredBudget budget)
    {
        var builder = new StringBuilder(64 + (budget.Headrooms.Count * 40));

        Budget(builder, "\nbudget HEURISTIC ", "surface", Surface(declared, installed, decoration), budget.Advertised);

        foreach (var headroom in budget.Headrooms)
        {
            if (Estimate(headroom.Tool, declared, installed, decoration) is { } tokens)
                Budget(builder, "\n  ", headroom.Tool, tokens, headroom.Tokens);
        }

        return builder.ToString();
    }

    public static int Characters(DeclaredTool tool, IReadOnlyDictionary<string, InstalledSchema> installed, int decoration) =>
        tool.Basis + decoration + (installed.TryGetValue(tool.Name, out var schema) ? schema.Frame : ToolSchemaEstimate.ToolFrame + (tool.Parameters * ToolSchemaEstimate.ParameterFrame));

    private static int Surface(IReadOnlyList<DeclaredTool> declared, IReadOnlyDictionary<string, InstalledSchema> installed, Func<string, int> decoration)
    {
        var characters = 0;

        foreach (var (name, schema) in installed)
            characters += schema.Basis + schema.Frame + decoration(name);

        foreach (var tool in declared)
            characters += installed.TryGetValue(tool.Name, out var known) ? tool.Basis - known.Basis : Characters(tool, installed, decoration(tool.Name));

        return SkillBudget.Estimated(characters);
    }

    private static int? Estimate(string name, IReadOnlyList<DeclaredTool> declared, IReadOnlyDictionary<string, InstalledSchema> installed, Func<string, int> decoration)
    {
        foreach (var tool in declared)
        {
            if (string.Equals(tool.Name, name, StringComparison.Ordinal))
                return ToolSchemaEstimate.Tokens(tool, installed, decoration(name));
        }

        return installed.TryGetValue(name, out var schema) ? SkillBudget.Estimated(schema.Basis + schema.Frame + decoration(name)) : null;
    }

    private static void Budget(StringBuilder builder, string lead, string label, int tokens, int budget) =>
        builder.Append(lead).Append(label).Append(CultureInfo.InvariantCulture, $" {tokens}/{budget} {(tokens > budget ? "over" : "left")}={Math.Abs(tokens - budget)}{(tokens > budget ? " BREAKS" : string.Empty)}");
}
