using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.Versioning;

namespace TerseSharp.Core.Journal;

[SupportedOSPlatform("windows10.0.16299")]
internal sealed class JournalFeed
{
    private const int PageBytes = 64 * 1024;
    private const long FarBehind = 8 * 1024 * 1024;
    private const int HeaderBytes = sizeof(long);

    private readonly VolumeJournal journal;
    private JournalPosition position;

    private JournalFeed(VolumeJournal journal, JournalPosition position)
    {
        this.journal = journal;
        this.position = position;
    }

    public static JournalFeed? Start(string root) =>
        VolumeJournal.Of(root) is { } journal && journal.Tip() is { } tip ? new(journal, tip) : null;

    public FolderPlace Locate(long folder) => journal.Locate(folder);

    public IReadOnlyList<JournalRecord>? Take()
    {
        if (journal.Tip() is not { } tip || tip.Journal != position.Journal || tip.Next - position.Next is < 0 or > FarBehind)
            return null;

        return tip.Next == position.Next ? [] : ReadUpTo(tip.Next);
    }

    private List<JournalRecord>? ReadUpTo(long end)
    {
        var page = ArrayPool<byte>.Shared.Rent(PageBytes);
        List<JournalRecord> taken = [];

        try
        {
            while (position.Next < end)
            {
                if (Turned(page.AsSpan(0, PageBytes)) is not { } filled)
                    return null;

                foreach (var record in new JournalPage(page.AsSpan(HeaderBytes, filled - HeaderBytes)))
                    taken.Add(record);
            }

            return taken;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(page);
        }
    }

    private int? Turned(Span<byte> page)
    {
        var filled = journal.Read(position, page);

        if (filled < HeaderBytes || BinaryPrimitives.ReadInt64LittleEndian(page) is var next && next <= position.Next)
            return null;

        position = position with { Next = next };

        return filled;
    }
}
