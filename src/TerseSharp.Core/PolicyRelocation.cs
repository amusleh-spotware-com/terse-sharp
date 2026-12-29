using System.Runtime.InteropServices;

namespace TerseSharp.Core;

internal static class PolicyRelocation
{
    public static bool IsMadeBy(string tool) => tool is "rename_symbol" or "move_type_to_file" or "move_type_to_namespace";

    public static IEnumerable<PolicyFinding> Charged(IReadOnlyList<PolicyFinding> held, IReadOnlyList<PolicyFinding> current)
    {
        var added = Added(held, current);

        return PolicyGate.Introduced(held, current).Where(finding => finding.Health is null && (PolicyBaseline.JudgesAName(finding.Rule)
            ? !held.Any(old => IsSameName(old, finding))
            : PolicyGate.Take(added, finding.Id)));
    }

    private static Dictionary<string, int> Added(IReadOnlyList<PolicyFinding> held, IReadOnlyList<PolicyFinding> current)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var finding in current)
            CollectionsMarshal.GetValueRefOrAddDefault(counts, finding.Id, out _)++;

        foreach (var finding in held)
            PolicyGate.Take(counts, finding.Id);

        return counts;
    }

    private static bool IsSameName(PolicyFinding held, PolicyFinding finding) =>
        string.Equals(held.Id, finding.Id, StringComparison.Ordinal) && string.Equals(held.Measured, finding.Measured, StringComparison.Ordinal);
}
