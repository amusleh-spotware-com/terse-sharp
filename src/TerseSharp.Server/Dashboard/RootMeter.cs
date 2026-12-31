namespace TerseSharp.Server.Dashboard;

internal sealed class RootMeter
{
    private static readonly AsyncLocal<RootMeter?> Current = new();

    private string? answering;

    public string? Answering => Volatile.Read(ref answering);

    public static RootMeter Begin() => Current.Value = new();

    public static void Answered(string root)
    {
        if (Current.Value is { } meter)
            Interlocked.CompareExchange(ref meter.answering, root, null);
    }
}
