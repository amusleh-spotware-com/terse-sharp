using System.Collections.Immutable;

namespace TerseSharp.Dashboard.Contracts;

public sealed record TimeBucket(DateTimeOffset Start, int Calls, int Errors, TokenFlow Tokens, Protection Protection)
{
    public bool Partial { get; init; }
}

public sealed record ToolUsage(string Tool, int Calls, int Errors, TokenFlow Tokens, Speed Speed);

public sealed record HourLoad(DayOfWeek Day, int Hour, int Calls);

public sealed record OverviewReport(Totals Current, Totals? Previous, ImmutableArray<TimeBucket> Timeline, ImmutableArray<ToolUsage> Tools)
{
    public required ImmutableArray<HourLoad> Hours { get; init; }

    public required ImmutableArray<CallRow> Latest { get; init; }

    public required ImmutableArray<RepositoryRow> Repositories { get; init; }

    public required TimeReport Time { get; init; }

    public decimal? PricePerMillion { get; init; }

    public MemoryReport Memory { get; init; } = MemoryReport.None;
}

public sealed record CallRow(long Id, DateTimeOffset At, string Repository, string Tool, string Outcome)
{
    public required string Session { get; init; }

    public required long Milliseconds { get; init; }

    public required long InputTokens { get; init; }

    public required long OutputTokens { get; init; }

    public long? SavedTokens { get; init; }

    public long? SavedMilliseconds { get; init; }

    public int Rejected { get; init; }

    public int Warned { get; init; }
}

public sealed record CallPage(int Total, ImmutableArray<CallRow> Rows, ImmutableArray<string> Tools);

public sealed record CallDetail(CallRow Call, string Arguments, string Answer, ImmutableArray<FindingRow> Findings)
{
    public required string Client { get; init; }

    public required string Version { get; init; }

    public required bool Clipped { get; init; }

    public long? BaselineTokens { get; init; }

    public required TimeSaved Time { get; init; }
}

public sealed record SessionRow(string Id, string Client, string Version, DateTimeOffset Started, DateTimeOffset Last)
{
    public required bool Live { get; init; }

    public required ImmutableArray<string> Repositories { get; init; }

    public required Totals Totals { get; init; }

    public required int SurfaceTokens { get; init; }
}

public sealed record SessionList(ImmutableArray<SessionRow> Rows);

public sealed record RepositoryRow(string Key, string Name, string Path, DateTimeOffset Last, Totals Totals)
{
    public required bool Exists { get; init; }
}

public sealed record RepositoryList(ImmutableArray<RepositoryRow> Rows)
{
    public DateTimeOffset? RecordedSince { get; init; }

    public MemoryReport Memory { get; init; } = MemoryReport.None;
}

public sealed record RepositoryDetail(RepositoryRow Repository, PolicyState Policy, ImmutableArray<ConfigFile> Files, ImmutableArray<RuleUsage> Rules)
{
    public MemoryShare? Memory { get; init; }
}

public sealed record ConfigFile(string Path, string Text, bool Shared);

public sealed record PolicyState(bool Configured, bool Active, bool AllowOverride, string? Failure, ImmutableArray<string> Ignored);
