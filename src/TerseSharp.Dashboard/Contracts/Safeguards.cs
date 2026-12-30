using System.Collections.Immutable;

namespace TerseSharp.Dashboard.Contracts;

public enum FindingVerdict
{
    Warned,
    Rejected,
    Overridden,
}

public sealed record RuleFinding(string Id, FindingVerdict Verdict, int Count, string Place, string Text);

public sealed record FindingRow(long CallId, DateTimeOffset At, string Repository, string Tool, RuleFinding Finding)
{
    public required string Key { get; init; }

    public required bool Security { get; init; }
}

public sealed record RuleUsage(string Id, string Key, string Group, string Action, int? Limit)
{
    public required bool Security { get; init; }

    public int Rejected { get; init; }

    public int Warned { get; init; }

    public int Overridden { get; init; }

    public DateTimeOffset? Last { get; init; }

    public int Hits => Rejected + Warned + Overridden;
}

public sealed record BlockRow(DateTimeOffset At, string Repository, string Tool, string Replacement, string Text);

public sealed record ProtectionReport(Totals Current, ImmutableArray<TimeBucket> Timeline, ImmutableArray<RuleUsage> Rules, ImmutableArray<FindingRow> Findings)
{
    public required ImmutableArray<NamedCount> Replacements { get; init; }

    public required ImmutableArray<BlockRow> Blocks { get; init; }

    public required ImmutableArray<NamedCount> Refusals { get; init; }
}
