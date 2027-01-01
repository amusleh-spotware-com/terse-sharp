namespace TerseSharp.Core.Journal;

internal readonly record struct JournalRecord(long File, uint Reason, bool IsFolder)
{
    private const uint Closed = 0x8000_0000;
    private const uint Deleted = 0x0000_0200;
    private const uint OldName = 0x0000_1000;
    private const uint NewName = 0x0000_2000;
    private const uint Link = 0x0010_0000;

    public long Parent { get; init; }

    public bool DeletesAFolder => IsFolder && (Reason & Deleted) is not 0;

    public bool RenamesAFolder => IsFolder && (Reason & (OldName | NewName)) is not 0;

    public bool LinksAFolder => IsFolder && (Reason & Link) is not 0;

    public bool IsClosed => (Reason & Closed) is not 0;

    public bool MovesAFolder => IsFolder && (Reason & (Deleted | OldName | NewName | Link)) is not 0;
}
