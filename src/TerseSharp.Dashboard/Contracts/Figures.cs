namespace TerseSharp.Dashboard.Contracts;

public sealed record TokenFlow(long Input, long Output, long Baseline, long Measured)
{
    public static TokenFlow None { get; } = new(0, 0, 0, 0);

    public long Saved => Baseline - Measured;

    public double SavedShare => Baseline is 0 ? 0 : (double)Saved / Baseline;
}

public sealed record Protection(int BrokenEdits, int PolicyRejections, int PolicyWarnings, int SecurityFindings, int BlockedTools)
{
    public static Protection None { get; } = new(0, 0, 0, 0, 0);

    public int RefusedGuesses { get; init; }

    public int Prevented => BrokenEdits + PolicyRejections + BlockedTools + RefusedGuesses;
}

public sealed record Speed(long Median, long Within95Percent);

public sealed record Totals(int Calls, int Errors, TokenFlow Tokens, Protection Protection, Speed Speed)
{
    public int Sessions { get; init; }

    public int Repositories { get; init; }

    public int MeasuredCalls { get; init; }

    public int UnattributedCalls { get; init; }
}

public sealed record NamedCount(string Name, int Count);
