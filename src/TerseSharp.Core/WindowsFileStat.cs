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

    private const int Unasked = -1;
    private const int NameMissing = unchecked((int)0xC000_0034);
    private const int PathMissing = unchecked((int)0xC000_003A);

    private const int WrittenOffset = 24;
    private const int ChangedOffset = 32;
    private const int LengthOffset = 48;
    private const int AttributesOffset = 56;

    private static readonly long FileTimeEpoch = DateTime.FromFileTimeUtc(0).Ticks;

    public static bool TryRead(string fullPath, out FileProof proof)
    {
        Span<byte> stat = stackalloc byte[StatBytes];
        var isRead = IsQueried(fullPath, stat);

        proof = isRead ? Decoded(stat) : FileProof.Unproven;

        return isRead;
    }

    public static FileSight See(string fullPath)
    {
        Span<byte> stat = stackalloc byte[StatBytes];

        return Status(fullPath, stat) switch
        {
            NameMissing or PathMissing => new(FileSightKind.Missing, FileProof.Unproven),
            < 0 => new(FileSightKind.Unknown, FileProof.Unproven),
            _ => (AttributesOf(stat) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) switch
            {
                0 => new(FileSightKind.File, Read(stat)),
                FileAttributes.Directory => new(FileSightKind.Folder, Read(stat)),
                _ => new(FileSightKind.Unknown, FileProof.Unproven),
            },
        };
    }

    public static bool TryIdentifyFolder(string fullPath, out long identity)
    {
        Span<byte> stat = stackalloc byte[StatBytes];
        var isRead = IsQueried(fullPath, stat);

        identity = BinaryPrimitives.ReadInt64LittleEndian(stat);

        return isRead && (AttributesOf(stat) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) is FileAttributes.Directory;
    }

    private static bool IsQueried(string fullPath, Span<byte> stat) => Status(fullPath, stat) >= 0;

    private static int Status(string fullPath, Span<byte> stat)
    {
        if (fullPath.Length > MaxPath || fullPath.StartsWith(NetworkPrefix, StringComparison.Ordinal) || fullPath.Contains('/', StringComparison.Ordinal))
            return Unasked;

        Span<char> name = stackalloc char[ObjectPrefix.Length + fullPath.Length];

        ObjectPrefix.CopyTo(name);
        fullPath.CopyTo(name[ObjectPrefix.Length..]);

        return Queried(name, stat);
    }

    private static FileAttributes AttributesOf(ReadOnlySpan<byte> stat) =>
        (FileAttributes)BinaryPrimitives.ReadInt32LittleEndian(stat[AttributesOffset..]);

    private static int Queried(ReadOnlySpan<char> path, Span<byte> stat)
    {
        var bytes = path.Length * sizeof(char);
        var status = stackalloc nint[2];

        fixed (char* text = path)
        fixed (byte* buffer = stat)
        {
            var name = stackalloc nint[2] { bytes | (bytes << LengthBits), (nint)text };
            var attributes = stackalloc nint[ObjectFields] { ObjectFields * sizeof(nint), 0, (nint)name, CaseInsensitive, 0, 0 };

            return NtQueryInformationByName(attributes, status, buffer, StatBytes, StatInformation);
        }
    }

    private static FileProof Decoded(ReadOnlySpan<byte> stat)
    {
        return (AttributesOf(stat) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) is 0
            ? Read(stat)
            : FileProof.Unproven;
    }

    private static FileProof Read(ReadOnlySpan<byte> stat) => new(
        FileTimeEpoch + BinaryPrimitives.ReadInt64LittleEndian(stat[WrittenOffset..]),
        FileTimeEpoch + BinaryPrimitives.ReadInt64LittleEndian(stat[ChangedOffset..]),
        BinaryPrimitives.ReadInt64LittleEndian(stat[LengthOffset..]),
        BinaryPrimitives.ReadInt64LittleEndian(stat));

    [LibraryImport("ntdll.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int NtQueryInformationByName(nint* attributes, nint* status, byte* information, uint length, int kind);
}
