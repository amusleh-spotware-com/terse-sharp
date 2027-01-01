using System.Buffers.Binary;

namespace TerseSharp.Core.Journal;

internal ref struct JournalPage(ReadOnlySpan<byte> records)
{
    private const int FileOffset = 8;
    private const int ParentOffset = 16;
    private const int ReasonOffset = 40;
    private const int AttributesOffset = 52;

    private ReadOnlySpan<byte> remaining = records;
    private int length;

    public readonly JournalRecord Current => new(
        BinaryPrimitives.ReadInt64LittleEndian(remaining[FileOffset..]),
        BinaryPrimitives.ReadUInt32LittleEndian(remaining[ReasonOffset..]),
        ((FileAttributes)BinaryPrimitives.ReadInt32LittleEndian(remaining[AttributesOffset..]) & FileAttributes.Directory) is not 0)
    {
        Parent = BinaryPrimitives.ReadInt64LittleEndian(remaining[ParentOffset..]),
    };

    public readonly JournalPage GetEnumerator() => this;

    public bool MoveNext()
    {
        remaining = remaining[length..];

        if (remaining.Length <= AttributesOffset)
            return false;

        length = BinaryPrimitives.ReadInt32LittleEndian(remaining);

        return length > AttributesOffset && length <= remaining.Length;
    }
}
