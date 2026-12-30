namespace TerseSharp.Server.Dashboard;

internal sealed class RunMeter
{
    private static readonly AsyncLocal<RunMeter?> Current = new();

    private long answered;

    public TimeSpan? Answered => Interlocked.Read(ref answered) is > 0 and var ticks ? TimeSpan.FromTicks(ticks) : null;

    public static RunMeter Begin() => Current.Value = new();

    public static void Repeated(TimeSpan took)
    {
        if (Current.Value is { } meter)
            Interlocked.Exchange(ref meter.answered, took.Ticks);
    }
}
