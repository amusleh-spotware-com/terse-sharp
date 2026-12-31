using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace TerseSharp.Server;

[SupportedOSPlatform("windows")]
internal static class OwnedCommand
{
    public static string? LineOf(int pid)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(string.Create(CultureInfo.InvariantCulture, $"SELECT * FROM Win32_Process WHERE ProcessId = {pid}"));
            using var found = searcher.Get();

            return found.OfType<ManagementObject>().Select(OwnLine).FirstOrDefault();
        }
        catch (Exception failure) when (failure is ManagementException or COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? OwnLine(ManagementObject process)
    {
        using (process)
            return IsMine(process) ? process["CommandLine"] as string : null;
    }

    private static bool IsMine(ManagementObject process)
    {
        using var me = WindowsIdentity.GetCurrent();
        object[] owner = [string.Empty];

        return process.InvokeMethod("GetOwnerSid", owner) is 0u && owner[0] is string sid && sid.Equals(me.User?.Value, StringComparison.Ordinal);
    }
}
