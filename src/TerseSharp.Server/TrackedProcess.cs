using System.Diagnostics;

namespace TerseSharp.Server;

internal readonly record struct TrackedProcess(int Id, DateTime Started)
{
    private static readonly TimeSpan ClockSlack = TimeSpan.FromMilliseconds(50);

    public bool IsRunning => IsSame(Find(Id));

    public static TrackedProcess? Find(int id)
    {
        if (!Process.TryGetProcessById(id, out var process))
            return null;

        using (process)
            return Identify(process);
    }

    public static TrackedProcess? Identify(Process process)
    {
        try
        {
            return new TrackedProcess(process.Id, process.StartTime.ToUniversalTime());
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    public bool IsBornWithin(DateTime after, DateTime before) => Started >= after - ClockSlack && Started <= before;

    public void Stop()
    {
        if (!Process.TryGetProcessById(Id, out var process))
            return;

        using (process)
            StopSame(process);
    }

    internal static bool IsShared(string name) =>
        name.Equals("dotnet", StringComparison.OrdinalIgnoreCase)
        || name.Equals("VBCSCompiler", StringComparison.OrdinalIgnoreCase)
        || name.Equals("MSBuild", StringComparison.OrdinalIgnoreCase);

    private void StopSame(Process process)
    {
        try
        {
            if (!process.SafeHandle.IsInvalid && IsSame(Identify(process)) && !IsShared(process.ProcessName))
                process.Kill();
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or NotSupportedException)
        {
        }
    }

    private bool IsSame(TrackedProcess? current) =>
        current is { } found && found.Id == Id && (found.Started - Started).Duration() <= ClockSlack;
}
