namespace TerseSharp.Core;

internal static class PolicyReport
{
    private const int GroupCap = 12;

    private const int PositionCap = 8;

    private const string MemoKey = "policy-fix";

    public static IEnumerable<string> Lines(string label, IReadOnlyList<PolicyFinding> findings, bool fixes = true)
    {
        var groups = Groups(findings);

        foreach (var group in groups.Take(GroupCap))
        {
            yield return label + "  " + Line(group);

            foreach (var remedy in fixes ? Unseen(group) : [])
                yield return "  fix: " + remedy;
        }

        if (groups.Length > GroupCap)
            yield return Rest(label, [.. groups.Skip(GroupCap)]);
    }

    public static IEnumerable<string> Explained(IReadOnlyList<PolicyFinding> findings) => Groups(findings)
        .Select(static group => Line(group) + string.Concat(group.Select(static finding => finding.FixLine()).Distinct(StringComparer.Ordinal)));

    private static IEnumerable<string> Unseen(PolicyFinding[] group) => group
        .Select(static finding => finding.Remedy)
        .Distinct(StringComparer.Ordinal)
        .Where(remedy => remedy.Length > 0 && OfferMemo.First(MemoKey, group[0].Id + remedy));

    private static PolicyFinding[][] Groups(IReadOnlyList<PolicyFinding> findings) =>
    [
        .. findings
            .DistinctBy(static finding => (finding.Id, finding.Path, finding.Line, finding.Column, finding.Measured))
            .GroupBy(static finding => (finding.Id, finding.Path))
            .Select(static group => group.ToArray()),
    ];

    private static string Rest(string label, PolicyFinding[][] hidden) => string.Create(
        CultureInfo.InvariantCulture,
        $"{label}  {hidden.Sum(static group => group.Length)} more under {hidden.Select(static group => group[0].Id).Distinct(StringComparer.Ordinal).Count()} rule(s) not shown - analyze changed=true lists them");

    private static string Line(PolicyFinding[] group) => group is [var single]
        ? single.Render()
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{group[0].Id}  {group[0].Path}  x{group.Length}  {string.Join(" | ", group.Take(PositionCap).Select(static finding => finding.Placed()))}{Hidden(group.Length)}");

    private static string Hidden(int count) => count > PositionCap
        ? string.Create(CultureInfo.InvariantCulture, $" | {count - PositionCap} more")
        : "";
}
