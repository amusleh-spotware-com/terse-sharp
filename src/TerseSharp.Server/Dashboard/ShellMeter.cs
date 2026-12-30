using System.Runtime.CompilerServices;

namespace TerseSharp.Server.Dashboard;

internal static class ShellMeter
{
    private static readonly AsyncLocal<StrongBox<long>?> Current = new();

    public static StrongBox<long> Begin() => Current.Value = new StrongBox<long>();

    public static void Add(int characters)
    {
        if (Current.Value is { } meter)
            Interlocked.Add(ref meter.Value, characters);
    }
}
