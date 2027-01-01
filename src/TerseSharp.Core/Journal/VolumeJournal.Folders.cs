using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core.Journal;

internal readonly record struct FolderPlace(string? Path, bool IsDenied);

internal sealed unsafe partial class VolumeJournal
{
    private const uint ReadAttributes = 0x80;
    private const int AccessDenied = 5;
    private const int LongestPath = 1024;

    public FolderPlace Locate(long folder)
    {
        var wanted = new FolderIdentity { Size = (uint)sizeof(FolderIdentity), Folder = folder };

        using var opened = OpenFileById(volume, &wanted, ReadAttributes, ShareAll, 0, BackupSemantics);

        return opened.IsInvalid ? new(null, Marshal.GetLastPInvokeError() is AccessDenied) : new(Named(opened), IsDenied: false);
    }

    private static string? Named(SafeFileHandle folder)
    {
        Span<char> name = stackalloc char[LongestPath];

        fixed (char* text = name)
        {
            var length = GetFinalPathNameByHandle(folder, text, LongestPath, 0);

            return length is > 0 and < LongestPath ? new string(name[..(int)length]) : null;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle OpenFileById(SafeFileHandle volume, FolderIdentity* identity, uint access, uint share, nint security, uint flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, char* path, uint length, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct FolderIdentity
    {
        public uint Size;
        public uint Kind;
        public long Folder;
        public long Unused;
    }
}
