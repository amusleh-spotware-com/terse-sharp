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
    public string? Code { get; init; }

    public string? Fix { get; init; }

    public string? Shape { get; init; }

    public string Id => Code ?? PolicyRules.Of(Rule).Id;

    public string Remedy => Fix ?? PolicyRules.Of(Rule).Remedy;

    public string Key => string.Create(
            CultureInfo.InvariantCulture,
            $"{Id}|{Path}|{Declaration}{(Shape is null ? null : "|")}{Shape}");

    public string Render() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Id}  {Path}:{Line}  {Declaration}  {Judged()}{Scoped()}");

    public string Placed() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Line} {Declaration} {Judged()}{Scoped()}");

    public string Diagnostic() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Id} {Severity()} Policy {Path}:{Line}:{Column}: {Declaration} - {Judged()}{(Fix is { Length: > 0 } ? "; " : null)}{Fix}{Scoped()}");

    public string Explain() => Render() + FixLine();

    public string FixLine() => Remedy.Length is 0
        ? ""
        : string.Create(CultureInfo.InvariantCulture, $"\n  fix: {Remedy}{(Exit is null ? null : "; ")}{Exit}");

    private string Judged() => Relation.Length is 0
        ? Measured
        : string.Create(CultureInfo.InvariantCulture, $"{Measured} {Relation} {Allowed}");

    private string? Scoped() => Override is null ? null : "  override=" + Override;

    private string Severity() => Action is PolicyAction.Reject ? "warning" : "info";
}
