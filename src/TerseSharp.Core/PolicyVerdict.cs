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

    internal TimeSpan Took { get; init; }

    public PolicyVerdict Joined(PolicyVerdict other) =>
        new([.. Rejected, .. other.Rejected], [.. Warned, .. other.Warned], AllowOverride && other.AllowOverride, Overridden, Notice ?? other.Notice)
        {
            Relaxed = [.. Relaxed, .. other.Relaxed],
            Notes = [.. Notes, .. other.Notes],
        };

    public IEnumerable<string> Lines(bool dryRun)
    {
        if (Notice is { } notice)
            yield return "WARNING " + PrintedOnce.Told(notice);

        foreach (var line in PolicyReport.Lines("WARNING policy", Warned))
            yield return line;

        foreach (var finding in Relaxed)
            yield return Relaxation(finding);

        foreach (var line in PolicyReport.Lines("WARNING policy overridden", Bypassed ? Rejected : [], fixes: false))
            yield return line;

        foreach (var explained in PolicyReport.Explained(dryRun && Blocks ? Rejected : []))
            yield return "WARNING would be rolled back by policy  " + explained;

        foreach (var note in Notes)
            yield return "NOTE policy  " + PrintedOnce.Told(note);
    }

    public ImmutableArray<string> Notes { get; init; } = [];

    public ImmutableArray<string> Skipped { get; init; } = [];

    private static string Relaxation(PolicyFinding finding) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE policy override {finding.Override} relaxed {(finding with { Override = null }).Render()} - {(finding.Action is PolicyAction.Reject ? "rejected" : "warned")} without it");

    public string Prefixed(bool dryRun, string response) => Lines(dryRun).ToArray() is [_, ..] lines ? string.Join('\n', [.. lines, response]) : response;
}
