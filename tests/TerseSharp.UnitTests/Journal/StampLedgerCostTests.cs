using System.Globalization;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Journal;

[CollectionDefinition(nameof(AllocationAlone), DisableParallelization = true)]
public sealed class AllocationAlone;

[Collection(nameof(AllocationAlone))]
public sealed class StampLedgerCostTests : IDisposable
{
    private const int Files = 1_000;
    private const int BytesPerFile = 60;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-sweep-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void Moved_WhereNoJournalWatches_KeepsNoRecordOfEveryFileItAsks()
    {
        var unwatched = new StampLedger(OperatingSystem.IsWindows() ? @"B:\no-such-drive" : directory.FullName);

        foreach (var index in Enumerable.Range(0, Files))
        {
            var path = Path.Combine(directory.FullName, string.Create(CultureInfo.InvariantCulture, $"File{index}.cs"));

            File.WriteAllText(path, "one");
            unwatched[path] = FileStamp.Of(path);
        }

        Assert.Empty(unwatched.Moved());
        Assert.InRange(Enumerable.Range(0, 10).Min(_ => Spent(unwatched)), 0, Files * BytesPerFile);
    }

    private static long Spent(StampLedger ledger)
    {
        var before = GC.GetTotalAllocatedBytes(precise: true);

        ledger.Moved();

        return GC.GetTotalAllocatedBytes(precise: true) - before;
    }
}
