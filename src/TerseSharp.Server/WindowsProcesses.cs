using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TerseSharp.Server;

[SupportedOSPlatform("windows")]
internal static partial class WindowsProcesses
{
    private const uint SnapProcess = 0x2;
    private const int IdOffset = 8;

    private static readonly int ParentOffset = nint.Size is 8 ? 32 : 24;
    private static readonly int EntrySize = nint.Size is 8 ? 568 : 556;

    public static List<ProcessRow> Read()
    {
        List<ProcessRow> rows = [with(512)];
        using var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        Span<byte> entry = stackalloc byte[EntrySize];

        entry.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(entry, EntrySize);

        for (var more = !snapshot.IsInvalid && Process32First(snapshot, ref entry[0]); more; more = Process32Next(snapshot, ref entry[0]))
            rows.Add(new ProcessRow(BinaryPrimitives.ReadInt32LittleEndian(entry[IdOffset..]), BinaryPrimitives.ReadInt32LittleEndian(entry[ParentOffset..])));

        return rows;
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(SafeFileHandle snapshot, ref byte entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(SafeFileHandle snapshot, ref byte entry);
}
