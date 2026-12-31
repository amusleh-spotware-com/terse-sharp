using System.Diagnostics;

namespace TerseSharp.Server.Dashboard;

internal sealed class RunMeter
{
    private static readonly AsyncLocal<RunMeter?> Current = new();

    private long answered;
    private long waited;

    public TimeSpan? Answered => Interlocked.Read(ref answered) is > 0 and var ticks ? TimeSpan.FromTicks(ticks) : null;

    public static RunMeter Begin() => Current.Value = new();

    public static void Repeated(TimeSpan took)
    {
        if (Current.Value is { } meter)
            Interlocked.Exchange(ref meter.answered, took.Ticks);
    }

    public static void Waited(TimeSpan time)
    {
        if (Current.Value is { } meter)
            Interlocked.Add(ref meter.waited, time.Ticks);
    }

    public static async Task<T> WaitedAsync<T>(Task<T> turn)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await turn.ConfigureAwait(false);

        Waited(Stopwatch.GetElapsedTime(started));

        return result;
    }

    public static TimeSpan Worked(TimeSpan took) => Current.Value is { } meter
        ? TimeSpan.FromTicks(Math.Max(0, took.Ticks - Interlocked.Read(ref meter.waited)))
        : took;
}
