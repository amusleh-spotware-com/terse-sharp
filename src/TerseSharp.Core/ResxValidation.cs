namespace TerseSharp.Core;

public readonly record struct ResxFinding(string Code, string Relative, string Key, string Kind, string Detail);

public static class ResxValidation
{
    private const string Unused = "RESX003";

    private static readonly string[] Default = ["RESX001", "RESX002", "RESX004", "RESX005", "RESX006", "RESX007", "RESX009"];

    public static async Task<Result<string>> ValidateAsync(
        LoadedWorkspace workspace,
        string? path,
        string? rules,
        bool includeUnused,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var index = workspace.Indexes.Resx();
        var families = Scope(index, workspace, path);

        if (families.Error is { } failure)
            return Result.Fail<string>(failure);

        var selected = Selected(rules, includeUnused);
        var facts = index.Facts([.. (families.Value ?? []).Where(static family => family.Kind is not ResxKind.WinForms)]);
        var unused = selected.Contains(Unused, StringComparer.OrdinalIgnoreCase)
            ? await KeyTokens.UnseenAsync(workspace.Indexes.Paths(), facts.SelectMany(static family => family.Neutral.Translatable).Select(static entry => entry.Name), cancellationToken).ConfigureAwait(false)
            : [];

        ResxFinding[] findings = [.. facts.SelectMany(family => Findings(family, selected, unused))];

        return Result.Ok(Render(
            findings,
            path is { Length: > 0 } ? path : "solution",
            maxResults,
            new ResxScope(facts.Length, selected)));
    }

    private static Result<IReadOnlyList<ResxFamily>> Scope(ResxIndex index, LoadedWorkspace workspace, string? path)
    {
        if (path is not { Length: > 0 })
            return Result.Ok<IReadOnlyList<ResxFamily>>(index.Families);

        var located = ResxTarget.Locate(workspace, path);

        return located.IsOk
            ? Result.Ok<IReadOnlyList<ResxFamily>>([located.Value!.Family])
            : Result.Fail<IReadOnlyList<ResxFamily>>(located.Error!);
    }

    private static string[] Selected(string? rules, bool includeUnused) => rules is { Length: > 0 }
        ? rules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        : [.. Default, .. includeUnused ? (string[])[Unused] : []];

    private static IEnumerable<ResxFinding> Findings(ResxFacts facts, string[] selected, HashSet<string> unused) =>
    [
        .. facts.Findings().Where(finding => selected.Contains(finding.Code, StringComparer.OrdinalIgnoreCase)),
        .. unused.Count is 0 ? [] : Unmentioned(facts, unused),
    ];

    private static IEnumerable<ResxFinding> Unmentioned(ResxFacts facts, HashSet<string> unused) => facts
        .Neutral
        .Translatable
        .Select(static entry => entry.Name)
        .Distinct(StringComparer.Ordinal)
        .Where(unused.Contains)
        .Select(name => new ResxFinding(
            Unused,
            facts.Family.Neutral.Relative,
            name,
            "UNUSED",
            "no C#, XAML or Razor reference found - HEURISTIC, a key composed at runtime cannot be seen"));

    private static string Render(ResxFinding[] findings, string scope, int maxResults, ResxScope checkedScope)
    {
        var response = new ResponseBuilder("resx_validate", scope);

        response.Summary(ResultCap.Shown(findings.Length, maxResults), findings.Length, "findings", "rules=");
        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"checked={checkedScope.Families} family(ies) rules={string.Join(',', checkedScope.Rules)}"));

        foreach (var finding in findings.Capped(maxResults))
        {
            response.Line(Describe(finding));
        }

        return response.ToString();
    }

    internal static ResxFinding[] FindingsOf(ResxIndex index, ResxFamily family) => family.Kind is ResxKind.WinForms
        ? []
        : [.. index.Facts([family])[0].Findings().Where(finding => Default.Contains(finding.Code, StringComparer.Ordinal))];

    internal static string Describe(ResxFinding finding) => string.Create(
        CultureInfo.InvariantCulture,
        $"{finding.Code}  {finding.Relative}  {finding.Key}  {finding.Kind}  {finding.Detail}");

    private readonly record struct ResxScope(int Families, IReadOnlyList<string> Rules);
}
