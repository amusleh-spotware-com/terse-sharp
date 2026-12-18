using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record PolicyFinding(
    PolicyRule Rule,
    PolicyAction Action,
    string Path,
    int Line,
    int Column,
    string Declaration,
    string Measured,
    string Allowed,
    string Relation = "exceeds",
    double? Health = null,
    string? Exit = null,
    string? Override = null,
    ImmutableArray<string> Smells = default)
{
    public string Key => string.Create(
            CultureInfo.InvariantCulture,
            $"{PolicyRules.Of(Rule).Id}|{Path}|{Declaration}");

    public string Render() => string.Create(
        CultureInfo.InvariantCulture,
        $"{PolicyRules.Of(Rule).Id}  {Path}:{Line}  {Declaration}  {Measured} {Relation} {Allowed}{Scoped()}");

    public string Diagnostic() => string.Create(
        CultureInfo.InvariantCulture,
        $"{PolicyRules.Of(Rule).Id} {Severity()} Policy {Path}:{Line}:{Column}: {Declaration} - {Measured} {Relation} {Allowed}{Scoped()}");

    public string Explain() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Render()}\n  fix: {PolicyRules.Of(Rule).Remedy}{(Exit is null ? null : "; ")}{Exit}");

    private string? Scoped() => Override is null ? null : "  override=" + Override;

    private string Severity() => Action is PolicyAction.Reject ? "warning" : "info";
}
