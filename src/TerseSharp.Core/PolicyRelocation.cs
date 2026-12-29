using System.Runtime.InteropServices;

namespace TerseSharp.Core;

internal static class PolicyRelocation
{
    public static bool IsMadeBy(string tool) => tool is "rename_symbol" or "move_type_to_file" or "move_type_to_namespace";

    public static IEnumerable<PolicyFinding> Charged(IReadOnlyList<PolicyFinding> held, IReadOnlyList<PolicyFinding> current)
    {
        var added = Added(held, current);

        return PolicyGate.Introduced(held, current).Where(finding => finding.Health is null && PolicyGate.Take(added, SubjectOf(finding)));
    }

    private static Dictionary<Subject, int> Added(IReadOnlyList<PolicyFinding> held, IReadOnlyList<PolicyFinding> current)
    {
        var counts = new Dictionary<Subject, int>();

        foreach (var finding in current)
            CollectionsMarshal.GetValueRefOrAddDefault(counts, SubjectOf(finding), out _)++;

        foreach (var finding in held)
            PolicyGate.Take(counts, SubjectOf(finding));

        return counts;
    }

    private static Subject SubjectOf(PolicyFinding finding) =>
        new(finding.Id, finding.Action, PolicyBaseline.JudgesAName(finding.Rule) ? finding.Measured : string.Empty);

    private readonly record struct Subject(string Id, PolicyAction Action, string Name);
}
