using System.Security.AccessControl;
using System.Security.Principal;

namespace TerseSharp.DashboardTests;

internal sealed class ClosedFolder : IDisposable
{
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly DirectoryInfo folder;

    public ClosedFolder(string path)
    {
        folder = new DirectoryInfo(path);
        Shut(closed: true);
    }

    public void Dispose() => Shut(closed: false);

    private void Shut(bool closed)
    {
        if (OperatingSystem.IsWindows())
            Denied(closed);
        else
            folder.UnixFileMode = closed ? UnixFileMode.None : Owner;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void Denied(bool closed)
    {
        using var user = WindowsIdentity.GetCurrent();
        var rule = new FileSystemAccessRule(user.User ?? throw new InvalidOperationException("no user"), FileSystemRights.Read | FileSystemRights.ReadAttributes, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny);
        var security = folder.GetAccessControl();

        if (closed)
            security.AddAccessRule(rule);
        else
            security.RemoveAccessRule(rule);

        folder.SetAccessControl(security);
    }
}
