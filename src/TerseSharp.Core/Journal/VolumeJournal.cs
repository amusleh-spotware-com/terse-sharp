using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Core.Journal;

internal readonly record struct JournalPosition(ulong Journal, long Next);

[SupportedOSPlatform("windows10.0.16299")]
internal sealed unsafe partial class VolumeJournal(SafeFileHandle volume)
{
    private const string Supported = "NTFS";
    private const int DriveLength = 3;
    private const uint Query = 0x0009_00F4;
    private const uint ReadUnprivileged = 0x0009_03AB;
    private const uint Traverse = 0x20;
    private const uint ShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x0200_0000;
    private const int TipBytes = 80;

    private static readonly ConcurrentDictionary<string, VolumeJournal?> Opened = new(StringComparer.OrdinalIgnoreCase);

    public static VolumeJournal? Of(string path) => Path.GetPathRoot(path) is { Length: DriveLength } drive
        ? Opened.GetOrAdd(drive, Open)
        : null;

    public JournalPosition? Tip()
    {
        var tip = stackalloc long[TipBytes / sizeof(long)];

        return DeviceIoControl(volume, Query, null, 0, tip, TipBytes, out _, 0)
            ? new((ulong)tip[0], tip[2])
            : null;
    }

    public int Read(JournalPosition from, Span<byte> page)
    {
        var request = new ReadRequest { Start = from.Next, Reasons = uint.MaxValue, Journal = from.Journal };

        fixed (byte* text = page)
            return DeviceIoControl(volume, ReadUnprivileged, &request, sizeof(ReadRequest), text, page.Length, out var filled, 0) ? filled : -1;
    }

    private static VolumeJournal? Open(string drive)
    {
        try
        {
            return new DriveInfo(drive).DriveFormat is Supported ? Opening(drive) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static VolumeJournal? Opening(string drive)
    {
        var volume = CreateFile(drive, Traverse, ShareAll, 0, OpenExisting, BackupSemantics, 0);

        if (!volume.IsInvalid && new VolumeJournal(volume) is var journal && journal.Tip() is not null)
            return journal;

        volume.Dispose();

        return null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, void* input, int inputBytes, void* output, int outputBytes, out int returned, nint overlapped);

    [StructLayout(LayoutKind.Sequential)]
    private struct ReadRequest
    {
        public long Start;
        public uint Reasons;
        public uint OnlyOnClose;
        public ulong Timeout;
        public ulong BytesToWaitFor;
        public ulong Journal;
    }
}
