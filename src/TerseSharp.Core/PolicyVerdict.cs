using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record PolicyVerdict(
    ImmutableArray<PolicyFinding> Rejected,
    ImmutableArray<PolicyFinding> Warned,
    bool AllowOverride,
    bool Overridden,
    string? Notice = null)
{
    public static PolicyVerdict Clean { get; } = new([], [], true, false);

    public bool Refused => !Rejected.IsEmpty && Overridden && !AllowOverride;

    public bool Blocks => !Rejected.IsEmpty && (!Overridden || !AllowOverride);

    public bool Bypassed => !Rejected.IsEmpty && Overridden && AllowOverride;

    public ImmutableArray<PolicyFinding> Relaxed { get; init; } = [];

    public PolicyVerdict Joined(PolicyVerdict other) =>
        new([.. Rejected, .. other.Rejected], [.. Warned, .. other.Warned], AllowOverride && other.AllowOverride, Overridden, Notice ?? other.Notice)
        {
            Relaxed = [.. Relaxed, .. other.Relaxed],
        };

    public IEnumerable<string> Lines(bool dryRun)
    {
        if (Notice is { } notice)
            yield return "WARNING " + notice;

        foreach (var finding in Warned)
            yield return string.Create(CultureInfo.InvariantCulture, $"WARNING policy  {finding.Render()}");

        foreach (var finding in Relaxed)
            yield return Relaxation(finding);

        foreach (var finding in Bypassed ? Rejected : [])
            yield return string.Create(CultureInfo.InvariantCulture, $"WARNING policy overridden  {finding.Render()}");

        foreach (var finding in dryRun && Blocks ? Rejected : [])
            yield return string.Create(CultureInfo.InvariantCulture, $"WARNING would be rolled back by policy  {finding.Explain()}");
    }

    private static string Relaxation(PolicyFinding finding) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE policy override {finding.Override} relaxed {(finding with { Override = null }).Render()} - {(finding.Action is PolicyAction.Reject ? "rejected" : "warned")} without it");

    public string Prefixed(bool dryRun, string response) => Lines(dryRun).ToArray() is [_, ..] lines ? string.Join('\n', [.. lines, response]) : response;
}
