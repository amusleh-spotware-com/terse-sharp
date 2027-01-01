using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

internal static class JournalSupport
{
    private const int Windows = 10;
    private const int FirstBuild = 16299;

    [SupportedOSPlatformGuard("windows10.0.16299")]
    public static bool IsAvailable => OperatingSystem.IsWindowsVersionAtLeast(Windows, 0, FirstBuild);
}
