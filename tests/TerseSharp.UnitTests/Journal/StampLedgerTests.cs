using System.Globalization;
using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Journal;

public sealed class StampLedgerTests : IDisposable
{
    private const int Files = 200;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-stamps-");
    private readonly StampLedger ledger;
    private readonly string[] paths;

    public StampLedgerTests()
    {
        ledger = new(directory.FullName);
        paths = [.. Enumerable.Range(0, Files).Select(Written)];

        foreach (var path in paths)
            ledger[path] = FileStamp.Of(path);
    }

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task Moved_AfterNothingChanged_AsksNoFileAgainWhereTheJournalProvesIt()
    {
        await SettledAsync();

        Assert.Equal(IsJournaled ? 0 : Files, ledger.Unproven);
        Assert.Empty(ledger.Moved());
    }

    [Fact]
    public async Task Moved_RightAfterEachWrite_NamesThatFileEveryTime()
    {
        await SettledAsync();

        for (var round = 0; round < 1_000; round++)
        {
            var path = paths[round * 7 % Files];

            await File.WriteAllTextAsync(path, round.ToString(CultureInfo.InvariantCulture), TestContext.Current.CancellationToken);

            Assert.Equal([path], ledger.Moved());
            Assert.Equal([path], ledger.Moved());

            ledger[path] = FileStamp.Of(path);

            Assert.Empty(ledger.Moved());
        }
    }

    [Fact]
    public async Task Moved_WhileAWriterKeepsTheFileOpen_NamesEveryWriteOfIt()
    {
        await SettledAsync();

        await using var open = new FileStream(paths[3], FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 0, FileOptions.Asynchronous);

        foreach (var pause in new[] { 20, 20, 2_500, 20 })
        {
            await open.WriteAsync("more"u8.ToArray(), TestContext.Current.CancellationToken);

            Assert.Equal([paths[3]], ledger.Moved());

            ledger[paths[3]] = FileStamp.Of(paths[3]);
            await Task.Delay(pause, TestContext.Current.CancellationToken);

            Assert.Empty(ledger.Moved());
        }
    }

    [Fact]
    public async Task Moved_AfterAnotherFileTookThePath_NamesThePath()
    {
        await SettledAsync();

        var saved = Path.Combine(directory.FullName, "saved.new");

        await File.WriteAllTextAsync(saved, "saved by an editor that replaces", TestContext.Current.CancellationToken);
        File.Move(saved, paths[5], overwrite: true);

        Assert.Equal([paths[5]], ledger.Moved());

        File.Delete(paths[6]);

        Assert.Equal([paths[5], paths[6]], ledger.Moved().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Moved_AfterTheFolderAboveWasSwapped_NamesEveryFileThatIsAnotherNow()
    {
        await SettledAsync();

        var folder = Path.GetDirectoryName(paths[0])!;
        var twin = folder + "-twin";

        Directory.CreateDirectory(twin);

        foreach (var path in paths.Take(3))
        {
            var copy = Path.Combine(twin, Path.GetFileName(path));

            await File.WriteAllTextAsync(copy, "twin", Encoding.UTF8, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(copy, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        Directory.Move(folder, folder + "-old");
        Directory.Move(twin, folder);

        Assert.Equal(Files, ledger.Moved().Length);
    }

    [Fact]
    public async Task Moved_ForAFileBehindALinkedFolder_AsksItOnEveryCall()
    {
        await SettledAsync();

        var link = Path.Combine(directory.FullName, "link");

        if (!IsLinked(link, Path.GetDirectoryName(paths[0])!))
            Assert.Skip("this account may not create symbolic links");

        var behind = Path.Combine(link, Path.GetFileName(paths[0]));

        ledger[behind] = FileStamp.Of(behind);

        Assert.Empty(ledger.Moved());
        Assert.Equal(IsJournaled ? 1 : Files + 1, ledger.Unproven);
    }

    private async Task SettledAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        Assert.Empty(ledger.Moved());

        while (IsJournaled && ledger.Unproven > 0)
        {
            await Task.Delay(100, limit.Token);

            Assert.Empty(ledger.Moved());
        }
    }

    private static bool IsLinked(string link, string target)
    {
        try
        {
            return Directory.CreateSymbolicLink(link, target).Exists;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool IsJournaled => JournalSupport.IsAvailable && VolumeJournal.Of(directory.FullName) is not null;

    private string Written(int index)
    {
        var folder = Directory.CreateDirectory(Path.Combine(directory.FullName, "src")).FullName;
        var path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"File{index:000}.cs"));

        File.WriteAllText(path, "one");
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        return path;
    }
}
