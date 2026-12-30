using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TerseSharp.Core;

[SupportedOSPlatform("windows10.0.16299")]
internal static unsafe partial class WindowsFileStat
{
    private const string ObjectPrefix = @"\??\";
    private const string NetworkPrefix = @"\\";
    private const int MaxPath = 1024;
    private const int StatInformation = 68;
    private const int StatBytes = 72;
    private const int CaseInsensitive = 0x40;
    private const int LengthBits = 16;
    private const int ObjectFields = 6;

    private const int WrittenOffset = 24;
    private const int ChangedOffset = 32;
    private const int LengthOffset = 48;
    private const int AttributesOffset = 56;

    private static readonly long FileTimeEpoch = DateTime.FromFileTimeUtc(0).Ticks;

    public static bool TryRead(string fullPath, out FileProof proof)
    {
        proof = FileProof.Unproven;

        if (fullPath.Length > MaxPath || fullPath.StartsWith(NetworkPrefix, StringComparison.Ordinal) || fullPath.Contains('/', StringComparison.Ordinal))
            return false;

        Span<char> name = stackalloc char[ObjectPrefix.Length + fullPath.Length];
        Span<byte> stat = stackalloc byte[StatBytes];

        ObjectPrefix.CopyTo(name);
        fullPath.CopyTo(name[ObjectPrefix.Length..]);

        if (!Queried(name, stat))
            return false;

        proof = Decoded(stat);

        return true;
    }

    private static bool Queried(ReadOnlySpan<char> path, Span<byte> stat)
    {
        var bytes = path.Length * sizeof(char);
        var status = stackalloc nint[2];

        fixed (char* text = path)
        fixed (byte* buffer = stat)
        {
            var name = stackalloc nint[2] { bytes | (bytes << LengthBits), (nint)text };
            var attributes = stackalloc nint[ObjectFields] { ObjectFields * sizeof(nint), 0, (nint)name, CaseInsensitive, 0, 0 };

            return NtQueryInformationByName(attributes, status, buffer, StatBytes, StatInformation) >= 0;
        }
    }

    private static FileProof Decoded(ReadOnlySpan<byte> stat)
    {
        var attributes = (FileAttributes)BinaryPrimitives.ReadInt32LittleEndian(stat[AttributesOffset..]);

        return (attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) is 0
            ? new(
                FileTimeEpoch + BinaryPrimitives.ReadInt64LittleEndian(stat[WrittenOffset..]),
                FileTimeEpoch + BinaryPrimitives.ReadInt64LittleEndian(stat[ChangedOffset..]),
                BinaryPrimitives.ReadInt64LittleEndian(stat[LengthOffset..]),
                BinaryPrimitives.ReadInt64LittleEndian(stat))
            : FileProof.Unproven;
    }

    [LibraryImport("ntdll.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NtQueryInformationByName(nint* attributes, nint* status, byte* information, uint length, int kind);
}
